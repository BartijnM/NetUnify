import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { routes } from '../App';
import type { JobDetailDto, JobStatus } from '../api/types';
import { SessionProvider } from '../session/SessionContext';
import { fakeApi, json, liander, problem, stedin, type Handler } from '../test/fakeApi';
import { timing } from './timing';

const admin: Record<string, Handler> = {
  'GET /api/v1/auth/me': () => json({ userName: 'beheerder', role: 'Admin' }),
  'GET /api/v1/auth/csrf': () => json({ token: 'csrf' }),
};
const analyst: Record<string, Handler> = {
  'GET /api/v1/auth/me': () => json({ userName: 'analist', role: 'Analyst' }),
};

const ID = '11111111-1111-1111-1111-111111111111';
const NEW_ID = '22222222-2222-2222-2222-222222222222';

function job(status: JobStatus, extra: Partial<JobDetailDto> = {}): JobDetailDto {
  return {
    jobId: ID, operator: 'Liander', dataset: 'Liander_Open_Data_Elektra/112', status,
    submittedAt: '2026-12-10T10:00:00Z', counts: null, sourceProfile: 'liander-lv-sample', discipline: 'electricity',
    selection: liander.selection, mappingVersion: 'liander-lv-v1', startedAt: null, finishedAt: null, retryOf: null,
    cancelRequested: false, countsAreFinal: false, errorCode: null, resultAvailable: false, ...extra,
  };
}

const emptyPage = () => json({ items: [], nextCursor: null });

function renderAt(path: string, handlers: Record<string, Handler>) {
  const { api, fetch } = fakeApi(handlers);
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  render(<SessionProvider api={api}><RouterProvider router={router} /></SessionProvider>);
  return { fetch, router };
}

const calls = (fetch: ReturnType<typeof renderAt>['fetch'], method: string, path: string) =>
  fetch.mock.calls.filter(([url, init]) => (init?.method ?? 'GET') === method && url.split('?')[0] === path);

const saved = { ...timing };
beforeEach(() => { timing.detailPollMs = 20; timing.listPollMs = 20; });
afterEach(() => { Object.assign(timing, saved); });

describe('jobslijst', () => {
  it('toont echte jobs met status, voorlopige en ontbrekende tellingen', async () => {
    renderAt('/jobs', {
      ...analyst,
      'GET /api/v1/jobs': () => json({ items: [
        job('queued'),
        { ...job('failed'), jobId: NEW_ID, operator: 'Enexis', counts: { read: 3, accepted: 1, quarantined: 0 } },
      ], nextCursor: null }),
    });
    const table = await screen.findByRole('table');
    const rows = within(table).getAllByRole('row');
    expect(rows).toHaveLength(3);
    expect(within(rows[1]!).getByText('Wachtend')).toBeInTheDocument();
    expect(within(rows[1]!).getByText('nog geen tellingen')).toBeInTheDocument();
    expect(within(rows[2]!).getByText('Mislukt')).toBeInTheDocument();
    expect(within(rows[2]!).getByText('3 / 1 / 0')).toBeInTheDocument();
    expect(within(rows[1]!).getByRole('link')).toHaveAttribute('href', `/jobs/${ID}`);
    expect(screen.queryByRole('heading', { name: 'Import starten' })).not.toBeInTheDocument();
  });

  it('filtert, bladert met dezelfde filters en toont lege resultaten', async () => {
    const user = userEvent.setup();
    const { fetch } = renderAt('/jobs', {
      ...analyst,
      'GET /api/v1/jobs': (_init, url) => {
        const query = new URL(url, 'http://x').searchParams;
        if (query.get('status') === 'cancelled') return emptyPage();
        if (query.get('cursor') === 'c1') return json({ items: [{ ...job('succeeded'), jobId: NEW_ID }], nextCursor: null });
        return json({ items: [job('succeeded')], nextCursor: 'c1' });
      },
    });
    await screen.findByRole('table');
    await user.selectOptions(screen.getByLabelText('Bron'), 'Enexis');
    await waitFor(() => expect(fetch.mock.calls.at(-1)![0]).toBe('/api/v1/jobs?limit=20&operator=Enexis'));
    await user.click(await screen.findByRole('button', { name: 'Meer jobs laden' }));
    await waitFor(() => expect(screen.getAllByRole('row')).toHaveLength(3));
    expect(fetch.mock.calls.at(-1)![0]).toBe('/api/v1/jobs?limit=20&cursor=c1&operator=Enexis');
    expect(screen.queryByRole('button', { name: 'Meer jobs laden' })).not.toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Status'), 'cancelled');
    expect(await screen.findByText('Geen jobs voor deze filters.')).toBeInTheDocument();
  });

  it('meldt een verlopen cursor en laadt de eerste pagina opnieuw', async () => {
    const user = userEvent.setup();
    renderAt('/jobs', {
      ...analyst,
      'GET /api/v1/jobs': (_init, url) => url.includes('cursor=')
        ? problem(400, 'INVALID_CURSOR') : json({ items: [job('succeeded')], nextCursor: 'c1' }),
    });
    await user.click(await screen.findByRole('button', { name: 'Meer jobs laden' }));
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('paginering is verlopen');
    expect(screen.queryByRole('button', { name: 'Meer jobs laden' })).not.toBeInTheDocument();
    await user.click(within(alert).getByRole('button', { name: 'Opnieuw proberen' }));
    expect(await screen.findByRole('button', { name: 'Meer jobs laden' })).toBeInTheDocument();
  });

  it('ververst actieve jobs automatisch en stopt bij een eindstatus', async () => {
    let polls = 0;
    renderAt('/jobs', {
      ...analyst,
      'GET /api/v1/jobs': () => json({ items: [job(++polls < 3 ? 'running' : 'succeeded')], nextCursor: null }),
    });
    expect(await screen.findByText('Geslaagd', { selector: '.badge' })).toBeInTheDocument();
    const settled = polls;
    expect(settled).toBe(3);
    await new Promise((r) => setTimeout(r, 100));
    expect(polls).toBe(settled);
  });

  it('meldt een ontbrekende sessie bij de jobslijst', async () => {
    renderAt('/jobs', { ...analyst, 'GET /api/v1/jobs': () => problem(401, 'UNAUTHORIZED') });
    expect(await screen.findByText('Uw sessie is verlopen of beëindigd. Meld u opnieuw aan.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1, name: 'Aanmelden' })).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
  });

  it('meldt een lege jobslijst', async () => {
    renderAt('/jobs', { ...analyst, 'GET /api/v1/jobs': emptyPage });
    expect(await screen.findByText('Er zijn nog geen importjobs.')).toBeInTheDocument();
  });
});

describe('import starten (Admin)', () => {
  const handlers = (post: Handler): Record<string, Handler> => ({
    ...admin,
    'GET /api/v1/jobs': emptyPage,
    'GET /api/v1/sources': () => json({ items: [liander, stedin] }),
    'POST /api/v1/jobs': post,
    [`GET /api/v1/jobs/${ID}`]: () => json(job('queued')),
    [`GET /api/v1/jobs/${ID}/audit`]: emptyPage,
  });

  it('toont selectie vóór starten, voorkomt dubbel aanvragen en opent het detail', async () => {
    const user = userEvent.setup();
    let release!: () => void;
    const gate = new Promise<void>((r) => { release = r; });
    const { fetch } = renderAt('/jobs', handlers(async () => { await gate; return json(job('queued'), 202); }));
    const form = await screen.findByRole('group', { name: 'Kies een vast bronprofiel' });
    expect(within(form).getByRole('radio', { name: /Stedin/ })).toBeDisabled();
    const start = screen.getByRole('button', { name: 'Import starten' });
    expect(start).toBeDisabled();
    await user.click(within(form).getByRole('radio', { name: /Liander/ }));
    expect(screen.getByText(/Dit start een echte bronaanroep/)).toHaveTextContent('Vaste EPSG:28992-bbox [210650, 467800, 210850, 468000]');
    await user.click(start);
    await user.click(screen.getByRole('button', { name: 'Bezig met aanvragen…' }));
    release();
    expect(await screen.findByRole('heading', { name: 'Import Liander' })).toBeInTheDocument();
    const posts = calls(fetch, 'POST', '/api/v1/jobs');
    expect(posts).toHaveLength(1);
    const init = posts[0]![1]!;
    expect(JSON.parse(String(init.body))).toEqual({ sourceProfile: 'liander-lv-sample', mappingVersion: 'liander-lv-v1' });
    const headers = new Headers(init.headers);
    expect(headers.get('Idempotency-Key')).toMatch(/^[0-9a-f-]{36}$/);
    expect(headers.get('X-CSRF-TOKEN')).toBe('csrf');
  });

  it('hergebruikt de sleutel na een netwerkfout en meldt een volle wachtrij', async () => {
    const user = userEvent.setup();
    let attempt = 0;
    const { fetch } = renderAt('/jobs', handlers(() => {
      attempt++;
      if (attempt === 1) throw new TypeError('Failed to fetch');
      if (attempt === 2) return problem(429, 'QUEUE_FULL');
      return json(job('queued'), 202);
    }));
    await user.click(await screen.findByRole('radio', { name: /Liander/ }));
    await user.click(screen.getByRole('button', { name: 'Import starten' }));
    expect(await screen.findByText(/veilig opnieuw verzenden/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Import starten' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('wachtrij is vol');
    await user.click(screen.getByRole('button', { name: 'Import starten' }));
    await screen.findByRole('heading', { name: 'Import Liander' });
    const keys = calls(fetch, 'POST', '/api/v1/jobs').map(([, init]) => new Headers(init!.headers).get('Idempotency-Key'));
    expect(keys).toHaveLength(3);
    expect(new Set(keys).size).toBe(1);
  });

  it('toont gebiedsprofielen niet als keuze maar verwijst naar de kaart', async () => {
    const area = { ...liander, sourceProfile: 'liander-lv-gebied', areaSelection: true,
      areaLimits: { maxAreaKm2: 25, maxRecords: 5000 }, selection: { kind: 'area', crs: 'EPSG:28992', maxAreaKm2: 25, maxRecords: 5000 } };
    renderAt('/jobs', { ...handlers(() => json(job('queued'), 202)), 'GET /api/v1/sources': () => json({ items: [liander, stedin, area] }) });
    const form = await screen.findByRole('group', { name: 'Kies een vast bronprofiel' });
    expect(within(form).getAllByRole('radio')).toHaveLength(2);
    const hint = screen.getByText(/Een eigen gebied importeren/);
    expect(hint).toHaveTextContent('(Liander) start u vanaf de kaart');
    expect(hint).toHaveTextContent('Maximaal 25 km² en 5000 lijnen per import.');
    expect(within(hint).getByRole('link', { name: 'kaart' })).toHaveAttribute('href', '/kaart');
  });

  it('meldt een verlopen sessie bij starten', async () => {
    const user = userEvent.setup();
    renderAt('/jobs', handlers(() => problem(401, 'UNAUTHORIZED')));
    await user.click(await screen.findByRole('radio', { name: /Liander/ }));
    await user.click(screen.getByRole('button', { name: 'Import starten' }));
    expect(await screen.findByText('Uw sessie is verlopen of beëindigd. Meld u opnieuw aan.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Import starten' })).not.toBeInTheDocument();
  });

  it('meldt onvoldoende rechten veilig', async () => {
    const user = userEvent.setup();
    renderAt('/jobs', handlers(() => problem(403, 'FORBIDDEN', 'trace-403')));
    await user.click(await screen.findByRole('radio', { name: /Liander/ }));
    await user.click(screen.getByRole('button', { name: 'Import starten' }));
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('geen toegang');
    expect(alert).toHaveTextContent('trace-403');
  });
});

describe('jobdetail', () => {
  it('pollt een lopende job tot de eindstatus en stopt daarna', async () => {
    let reads = 0;
    renderAt(`/jobs/${ID}`, {
      ...analyst,
      [`GET /api/v1/jobs/${ID}`]: () => {
        reads++;
        return reads < 3
          ? json(job('running', { startedAt: '2026-12-10T10:00:01Z', counts: { read: 5, accepted: 4, quarantined: 1 } }))
          : json(job('succeeded', { startedAt: '2026-12-10T10:00:01Z', finishedAt: '2026-12-10T10:00:05Z',
            counts: { read: 23, accepted: 23, quarantined: 0 }, countsAreFinal: true, resultAvailable: true }));
      },
      [`GET /api/v1/jobs/${ID}/audit`]: () => json({ items: [
        { eventId: 'e1', at: '2026-12-10T10:00:00Z', eventType: 'submitted', actorId: 'beheerder', fromStatus: null, toStatus: 'queued', errorCode: null, traceId: null },
      ], nextCursor: null }),
      [`GET /api/v1/jobs/${ID}/errors`]: emptyPage,
    });
    expect(await screen.findByText('(voorlopig)')).toBeInTheDocument();
    expect(screen.getByText(/Bezig is nog geen publicatie/)).toBeInTheDocument();
    expect(screen.getByText('Quarantaine is beschikbaar nadat de job is afgerond.')).toBeInTheDocument();
    expect(await screen.findByText('Opgeslagen en gepubliceerd')).toBeInTheDocument();
    expect(screen.queryByText('(voorlopig)')).not.toBeInTheDocument();
    expect(await screen.findByText('Geen records in quarantaine.')).toBeInTheDocument();
    expect(screen.getByText(/Aangevraagd$/, { selector: 'li' })).toBeInTheDocument();
    const settled = reads;
    await new Promise((r) => setTimeout(r, 100));
    expect(reads).toBe(settled);
    expect(screen.queryByRole('group', { name: 'Jobacties' })).not.toBeInTheDocument();
  });

  it('annuleert een wachtende job na bevestiging', async () => {
    const user = userEvent.setup();
    let cancelled = false;
    const { fetch } = renderAt(`/jobs/${ID}`, {
      ...admin,
      [`GET /api/v1/jobs/${ID}`]: () => json(cancelled ? job('cancelled', { cancelRequested: true, finishedAt: '2026-12-10T10:00:02Z' }) : job('queued')),
      [`POST /api/v1/jobs/${ID}/cancel`]: () => { cancelled = true; return json({ jobId: ID, status: 'cancelled', cancelRequested: true }, 202); },
      [`GET /api/v1/jobs/${ID}/audit`]: emptyPage,
      [`GET /api/v1/jobs/${ID}/errors`]: emptyPage,
    });
    await user.click(await screen.findByRole('button', { name: 'Import annuleren' }));
    expect(calls(fetch, 'POST', `/api/v1/jobs/${ID}/cancel`)).toHaveLength(0);
    await user.click(screen.getByRole('button', { name: 'Bevestig annuleren' }));
    expect(await screen.findByText('Geannuleerd', { selector: '.badge' })).toBeInTheDocument();
    expect(calls(fetch, 'POST', `/api/v1/jobs/${ID}/cancel`)).toHaveLength(1);
    expect(screen.getByRole('button', { name: 'Opnieuw proberen (nieuwe poging)' })).toBeInTheDocument();
  });

  it('toont een geregistreerd annuleringsverzoek zolang de job nog loopt', async () => {
    renderAt(`/jobs/${ID}`, {
      ...admin,
      [`GET /api/v1/jobs/${ID}`]: () => json(job('running', { cancelRequested: true, startedAt: '2026-12-10T10:00:01Z' })),
      [`GET /api/v1/jobs/${ID}/audit`]: emptyPage,
    });
    expect(await screen.findByText(/Annuleringsverzoek geregistreerd/)).toBeInTheDocument();
    expect(screen.getByText('Bezig', { selector: '.badge' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Import annuleren' })).not.toBeInTheDocument();
  });

  it('meldt dat annuleren te laat is en leest de status opnieuw', async () => {
    const user = userEvent.setup();
    let finished = false;
    renderAt(`/jobs/${ID}`, {
      ...admin,
      [`GET /api/v1/jobs/${ID}`]: () => json(finished ? job('succeeded', { countsAreFinal: true, resultAvailable: true,
        counts: { read: 1, accepted: 1, quarantined: 0 } }) : job('running', { startedAt: '2026-12-10T10:00:01Z' })),
      [`POST /api/v1/jobs/${ID}/cancel`]: () => { finished = true; return problem(409, 'CANCEL_TOO_LATE'); },
      [`GET /api/v1/jobs/${ID}/audit`]: emptyPage,
      [`GET /api/v1/jobs/${ID}/errors`]: emptyPage,
    });
    await user.click(await screen.findByRole('button', { name: 'Import annuleren' }));
    await user.click(screen.getByRole('button', { name: 'Bevestig annuleren' }));
    expect(await screen.findByText('Geslaagd', { selector: '.badge' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Import annuleren' })).not.toBeInTheDocument();
  });

  it('start een retry als nieuwe poging met dezelfde sleutel bij herhaling', async () => {
    const user = userEvent.setup();
    let attempt = 0;
    const { fetch } = renderAt(`/jobs/${ID}`, {
      ...admin,
      [`GET /api/v1/jobs/${ID}`]: () => json(job('failed', { errorCode: 'SOURCE_HTTP_ERROR', startedAt: '2026-12-10T10:00:01Z', finishedAt: '2026-12-10T10:00:31Z' })),
      [`GET /api/v1/jobs/${ID}/audit`]: emptyPage,
      [`GET /api/v1/jobs/${ID}/errors`]: emptyPage,
      [`POST /api/v1/jobs/${ID}/retry`]: () => {
        if (++attempt === 1) throw new TypeError('Failed to fetch');
        return json({ ...job('queued'), jobId: NEW_ID, retryOf: ID }, 202);
      },
      [`GET /api/v1/jobs/${NEW_ID}`]: () => json({ ...job('queued'), jobId: NEW_ID, retryOf: ID }),
      [`GET /api/v1/jobs/${NEW_ID}/audit`]: emptyPage,
    });
    expect(await screen.findByText(/niet bereikbaar of antwoordde niet binnen 30 seconden/)).toBeInTheDocument();
    expect(await screen.findByText(/Geen definitieve quarantaine/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Opnieuw proberen (nieuwe poging)' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('niet bereikbaar');
    await user.click(screen.getByRole('button', { name: 'Opnieuw proberen (nieuwe poging)' }));
    const link = await screen.findByRole('link', { name: 'vorige poging' });
    expect(link).toHaveAttribute('href', `/jobs/${ID}`);
    expect(screen.getByText(NEW_ID)).toBeInTheDocument();
    const keys = calls(fetch, 'POST', `/api/v1/jobs/${ID}/retry`).map(([, init]) => new Headers(init!.headers).get('Idempotency-Key'));
    expect(keys).toHaveLength(2);
    expect(keys[0]).toBe(keys[1]);
  });

  it('toont quarantaineredenen en bladert door de audit', async () => {
    const user = userEvent.setup();
    const event = (id: string, type: string) => ({ eventId: id, at: '2026-12-10T10:00:00Z', eventType: type, actorId: 'system', fromStatus: null, toStatus: 'succeeded', errorCode: null, traceId: null });
    renderAt(`/jobs/${ID}`, {
      ...analyst,
      [`GET /api/v1/jobs/${ID}`]: () => json(job('succeeded', { countsAreFinal: true, resultAvailable: true, counts: { read: 2, accepted: 1, quarantined: 1 } })),
      [`GET /api/v1/jobs/${ID}/errors`]: () => json({ items: [{ recordNumber: 7, sourceRecordId: null, reasonCode: 'SOURCE_ID_DUPLICATE' }], nextCursor: null }),
      [`GET /api/v1/jobs/${ID}/audit`]: (_init, url) => url.includes('cursor=a1')
        ? json({ items: [event('e2', 'published')], nextCursor: null })
        : json({ items: [event('e1', 'started')], nextCursor: 'a1' }),
    });
    const row = (await screen.findByText(/Bron-ID komt meer dan eens voor/)).closest('tr')!;
    expect(within(row).getByText('onbekend')).toBeInTheDocument();
    await user.click(await screen.findByRole('button', { name: 'Meer laden' }));
    expect(await screen.findByText(/Geslaagd en gepubliceerd/)).toBeInTheDocument();
    expect(screen.getByText(/Gestart door worker/)).toBeInTheDocument();
  });

  it('meldt een onbekende job', async () => {
    renderAt(`/jobs/${ID}`, { ...analyst, [`GET /api/v1/jobs/${ID}`]: () => problem(404, 'JOB_NOT_FOUND') });
    expect(await screen.findByRole('heading', { name: 'Job niet gevonden' })).toBeInTheDocument();
  });

  it('toont geen acties voor een Analyst', async () => {
    renderAt(`/jobs/${ID}`, {
      ...analyst,
      [`GET /api/v1/jobs/${ID}`]: () => json(job('failed', { errorCode: 'JOB_TIMEOUT' })),
      [`GET /api/v1/jobs/${ID}/audit`]: emptyPage,
      [`GET /api/v1/jobs/${ID}/errors`]: emptyPage,
    });
    expect(await screen.findByText(/langer dan 120 seconden/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Opnieuw proberen \(nieuwe poging\)/ })).not.toBeInTheDocument();
  });
});
