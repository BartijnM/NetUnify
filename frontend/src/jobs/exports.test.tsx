import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { routes } from '../App';
import { ApiClient, ApiError, fileNameFrom } from '../api/client';
import type { JobDetailDto, JobStatus } from '../api/types';
import { SessionProvider } from '../session/SessionContext';
import { fakeApi, fakeFetch, json, liander, problem, type Handler } from '../test/fakeApi';
import { fileSaver } from './Exports';

const ID = '44444444-4444-4444-4444-444444444444';

function job(status: JobStatus, extra: Partial<JobDetailDto> = {}): JobDetailDto {
  return {
    jobId: ID, operator: 'Liander', dataset: liander.dataset, status, submittedAt: '2026-12-10T10:00:00Z',
    counts: { read: 2, accepted: 1, quarantined: 1 }, sourceProfile: liander.sourceProfile, discipline: 'electricity',
    selection: liander.selection, mappingVersion: liander.mappingVersion, startedAt: '2026-12-10T10:00:01Z',
    finishedAt: status === 'queued' || status === 'running' ? null : '2026-12-10T10:00:05Z', retryOf: null,
    cancelRequested: false, countsAreFinal: status !== 'queued' && status !== 'running', errorCode: status === 'failed' ? 'SOURCE_HTTP_ERROR' : null,
    resultAvailable: status === 'succeeded', ...extra,
  };
}

const geojson = (body = '{"type":"FeatureCollection","features":[]}') => new Response(body, {
  status: 200, headers: { 'Content-Type': 'application/geo+json', 'Content-Disposition': `attachment; filename="netunify-${ID}.geojson"` },
});
const csv = () => new Response('jobId,recordNumber,sourceRecordId,reasonCode\r\n', {
  status: 200, headers: { 'Content-Type': 'text/csv; charset=utf-8', 'Content-Disposition': `attachment; filename=netunify-${ID}-errors.csv; filename*=UTF-8''netunify-${ID}-errors.csv` },
});

function renderJob(status: JobStatus, extra: Record<string, Handler> = {}) {
  const { api, fetch } = fakeApi({
    'GET /api/v1/auth/me': () => json({ userName: 'analist', role: 'Analyst' }),
    [`GET /api/v1/jobs/${ID}`]: () => json(job(status)),
    [`GET /api/v1/jobs/${ID}/audit`]: () => json({ items: [], nextCursor: null }),
    [`GET /api/v1/jobs/${ID}/errors`]: () => json({ items: [], nextCursor: null }),
    [`GET /api/v1/jobs/${ID}/exports/assets`]: () => geojson(),
    [`GET /api/v1/jobs/${ID}/exports/errors`]: csv,
    ...extra,
  });
  render(<SessionProvider api={api}><RouterProvider router={createMemoryRouter(routes, { initialEntries: [`/jobs/${ID}`] })} /></SessionProvider>);
  return fetch;
}

const exportCalls = (fetch: ReturnType<typeof renderJob>) =>
  fetch.mock.calls.map(([url]) => url).filter((url) => url.includes('/exports/'));

let saved: { fileName: string; blob: Blob }[];
beforeEach(() => {
  saved = [];
  vi.spyOn(fileSaver, 'save').mockImplementation((file) => { saved.push(file); });
});

async function exportsSection() {
  return (await screen.findByRole('heading', { name: 'Exports' })).closest('section')!;
}

describe('exports op het jobdetail', () => {
  it('downloadt GeoJSON en CSV van een geslaagde poging met de servernaam (ook voor Analyst)', async () => {
    const user = userEvent.setup();
    const fetch = renderJob('succeeded');
    const section = await exportsSection();
    await user.click(within(section).getByRole('button', { name: 'Download GeoJSON' }));
    expect(await within(section).findByText(`netunify-${ID}.geojson`)).toBeInTheDocument();
    await user.click(within(section).getByRole('button', { name: 'Download CSV' }));
    expect(await within(section).findByText(`netunify-${ID}-errors.csv`)).toBeInTheDocument();
    expect(saved.map((f) => f.fileName)).toEqual([`netunify-${ID}.geojson`, `netunify-${ID}-errors.csv`]);
    expect(await saved[1]!.blob.text()).toBe('jobId,recordNumber,sourceRecordId,reasonCode\r\n');
    expect(exportCalls(fetch)).toEqual([`/api/v1/jobs/${ID}/exports/assets`, `/api/v1/jobs/${ID}/exports/errors`]);
    const init = fetch.mock.calls.find(([url]) => url.endsWith('/exports/errors'))![1]!;
    expect(init.credentials).toBe('same-origin');
    expect(new Headers(init.headers).get('Accept')).toBe('text/csv, application/problem+json');
  });

  it('blokkeert beide exports zolang de poging loopt, met uitleg', async () => {
    const fetch = renderJob('running');
    const section = await exportsSection();
    expect(within(section).getByRole('button', { name: 'Download GeoJSON' })).toBeDisabled();
    expect(within(section).getByRole('button', { name: 'Download CSV' })).toBeDisabled();
    expect(section).toHaveTextContent('Beschikbaar zodra deze poging is geslaagd.');
    expect(section).toHaveTextContent('Beschikbaar zodra deze poging is afgerond.');
    expect(exportCalls(fetch)).toEqual([]);
  });

  it('blokkeert GeoJSON van een mislukte poging en laat de quarantaine-CSV met kanttekening toe', async () => {
    renderJob('failed');
    const section = await exportsSection();
    expect(within(section).getByRole('button', { name: 'Download GeoJSON' })).toBeDisabled();
    expect(section).toHaveTextContent('geen gepubliceerd resultaat. Een eerdere geslaagde publicatie blijft geldig.');
    expect(within(section).getByRole('button', { name: 'Download CSV' })).toBeEnabled();
    expect(section).toHaveTextContent('geen definitieve controle van de bron');
  });

  it('toont een 409 van de server als melding en start geen download', async () => {
    const user = userEvent.setup();
    renderJob('succeeded', { [`GET /api/v1/jobs/${ID}/exports/assets`]: () => problem(409, 'RESULT_NOT_AVAILABLE', 'trace-409') });
    const section = await exportsSection();
    await user.click(within(section).getByRole('button', { name: 'Download GeoJSON' }));
    const alert = await within(section).findByRole('alert');
    expect(alert).toHaveTextContent('geen resultaat beschikbaar');
    expect(alert).toHaveTextContent('trace-409');
    expect(saved).toEqual([]);
  });

  it('meldt een verlopen sessie, een netwerkfout en een onverwacht antwoord', async () => {
    const user = userEvent.setup();
    let attempt = 0;
    renderJob('succeeded', {
      [`GET /api/v1/jobs/${ID}/exports/assets`]: () => {
        attempt++;
        if (attempt === 1) throw new TypeError('Failed to fetch');
        if (attempt === 2) return new Response('<html>', { status: 200, headers: { 'Content-Type': 'text/html' } });
        return problem(401, 'UNAUTHORIZED');
      },
    });
    const section = await exportsSection();
    const button = within(section).getByRole('button', { name: 'Download GeoJSON' });
    await user.click(button);
    expect(await within(section).findByText(/server is niet bereikbaar/)).toBeInTheDocument();
    await user.click(button);
    expect(await within(section).findByText(/onverwacht antwoord/)).toBeInTheDocument();
    await user.click(button);
    expect(await screen.findByText('Uw sessie is verlopen of beëindigd. Meld u opnieuw aan.')).toBeInTheDocument();
    expect(saved).toEqual([]);
  });

  it('haalt bij dubbel klikken maar één keer op', async () => {
    const user = userEvent.setup();
    let release!: () => void;
    const gate = new Promise<void>((r) => { release = r; });
    const fetch = renderJob('succeeded', { [`GET /api/v1/jobs/${ID}/exports/assets`]: async () => { await gate; return geojson(); } });
    const section = await exportsSection();
    await user.click(within(section).getByRole('button', { name: 'Download GeoJSON' }));
    await user.click(within(section).getByRole('button', { name: 'Bezig met ophalen…' }));
    release();
    await within(section).findByText(`netunify-${ID}.geojson`);
    expect(exportCalls(fetch)).toHaveLength(1);
    expect(saved).toHaveLength(1);
  });
});

describe('download in de API-client', () => {
  it('beperkt de bestandsnaam tot veilige tekens', () => {
    expect(fileNameFrom('attachment; filename="netunify-1.geojson"')).toBe('netunify-1.geojson');
    expect(fileNameFrom("attachment; filename=x.csv; filename*=UTF-8''netunify-2-errors.csv")).toBe('netunify-2-errors.csv');
    expect(fileNameFrom('attachment; filename="../../etc/passwd"')).toBeNull();
    expect(fileNameFrom('attachment; filename=".bashrc"')).toBeNull();
    expect(fileNameFrom('attachment; filename="met spatie.csv"')).toBeNull();
    expect(fileNameFrom(`attachment; filename="${'a'.repeat(129)}"`)).toBeNull();
    expect(fileNameFrom("attachment; filename*=UTF-8''%E0%A4%A")).toBeNull();
    expect(fileNameFrom(null)).toBeNull();
  });

  it('valt terug op een vaste naam en controleert het type', async () => {
    const client = new ApiClient(fakeFetch({
      'GET /api/v1/a': () => new Response('{}', { status: 200, headers: { 'Content-Type': 'application/geo+json' } }),
      'GET /api/v1/b': () => new Response('{}', { status: 200, headers: { 'Content-Type': 'application/json' } }),
    }));
    expect((await client.download('/api/v1/a', 'json', 'reserve.geojson')).fileName).toBe('reserve.geojson');
    await expect(client.download('/api/v1/b', 'csv', 'x.csv')).rejects.toEqual(new ApiError(200, 'INVALID_RESPONSE'));
  });
});
