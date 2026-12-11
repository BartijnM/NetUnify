import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { describe, expect, it } from 'vitest';
import { routes } from './App';
import { ApiClient } from './api/client';
import { NetUnifyApi } from './api/netunify';
import { SessionProvider } from './session/SessionContext';
import { emptyInsights, fakeApi, json, liander, problem, stedin, type Handler } from './test/fakeApi';

function renderApp(handlers: Record<string, Handler>, path = '/') {
  const { api, fetch } = fakeApi(handlers);
  renderWith(api, path);
  return fetch;
}

function renderWith(api: NetUnifyApi, path: string) {
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  render(<SessionProvider api={api}><RouterProvider router={router} /></SessionProvider>);
}

const authenticated: Record<string, Handler> = {
  'GET /api/v1/auth/me': () => json({ userName: 'analist', role: 'Analyst' }),
};

const publishedInsights = {
  ...emptyInsights,
  snapshots: [{
    snapshotId: 's1', jobId: 'j1', sourceProfile: 'liander-lv-sample', operator: 'Liander', voltageClass: 'LV',
    mappingVersion: 'liander-lv-v1', sourceDataset: 'Liander_Open_Data_Elektra/112', selection: liander.selection,
    retrievedAt: '2026-12-10T09:59:00Z', sourceDate: null, publishedAt: '2026-12-10T10:00:00Z', current: true,
  }],
  importQuality: [{
    snapshotId: 's1', jobId: 'j1', sourceProfile: 'liander-lv-sample', operator: 'Liander', read: 23, accepted: 23,
    quarantined: 0, acceptedPercent: 100, quarantinedPercent: 0, quarantineReasons: [], sourceIdsPresent: 23,
    sourceIdsPresentPercent: 100, extraDuplicateOccurrences: 0, duplicateRejectedRecords: 0, geometriesUsable: null,
    geometriesUsablePercent: null, knownVoltageKv: 0, knownVoltageKvPercent: 0, knownMaterial: 0, knownMaterialPercent: null,
    notes: [],
  }],
  notes: [],
};

describe('layout en navigatie', () => {
  it('toont casusgrens, skiplink, hoofdnavigatie en sessie', async () => {
    renderApp({ ...authenticated, 'GET /api/v1/sources': () => json({ items: [] }), 'GET /api/v1/insights': () => json(emptyInsights) });
    expect(screen.getByRole('note')).toHaveTextContent('Geen KLIC en geen informatie voor graafveiligheid.');
    expect(screen.getByRole('link', { name: 'Naar hoofdinhoud' })).toHaveAttribute('href', '#main');
    const nav = screen.getByRole('navigation', { name: 'Hoofdnavigatie' });
    expect(within(nav).getByRole('link', { name: 'Overzicht' })).toHaveAttribute('aria-current', 'page');
    expect(await screen.findByText('analist (Analyst)')).toBeInTheDocument();
    expect(screen.getByRole('main')).toHaveAttribute('id', 'main');
  });

  it('navigeert met het toetsenbord en verplaatst de focus naar de hoofdinhoud', async () => {
    const user = userEvent.setup();
    renderApp({ ...authenticated, 'GET /api/v1/sources': () => json({ items: [] }), 'GET /api/v1/insights': () => json(emptyInsights) });
    const nav = screen.getByRole('navigation', { name: 'Hoofdnavigatie' });
    within(nav).getByRole('link', { name: 'Bronnen en beperkingen' }).focus();
    await user.keyboard('{Enter}');
    expect(await screen.findByRole('heading', { level: 1, name: 'Bronnen en beperkingen' })).toBeInTheDocument();
    expect(screen.getByText(/Geen landelijke dekking/)).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Bronnen en beperkingen' })).toHaveAttribute('aria-current', 'page');
    await waitFor(() => expect(screen.getByRole('main')).toHaveFocus());
  });

  it('heeft een bedienbaar menu voor kleine schermen', async () => {
    const user = userEvent.setup();
    renderApp({ ...authenticated, 'GET /api/v1/sources': () => json({ items: [] }), 'GET /api/v1/insights': () => json(emptyInsights) });
    const toggle = screen.getByRole('button', { name: 'Menu' });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    expect(document.getElementById(toggle.getAttribute('aria-controls')!)).toBe(screen.getByRole('navigation', { name: 'Hoofdnavigatie' }));
    await user.click(toggle);
    expect(toggle).toHaveAttribute('aria-expanded', 'true');
    await user.click(screen.getByRole('link', { name: 'Bronnen en beperkingen' }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Bronnen en beperkingen' })).toBeInTheDocument();
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
  });

  it('toont een nette pagina voor een onbekende route', async () => {
    renderApp(authenticated, '/bestaat-niet');
    expect(await screen.findByRole('heading', { name: 'Pagina niet gevonden' })).toBeInTheDocument();
    expect(screen.getByRole('note')).toBeInTheDocument();
  });
});

describe('overzicht', () => {
  it('toont catalogus, beschikbaarheid, publicatie en onbekende waarden eerlijk', async () => {
    renderApp({
      ...authenticated,
      'GET /api/v1/sources': () => json({ items: [liander, stedin] }),
      'GET /api/v1/insights': () => json(publishedInsights),
    });
    expect(screen.getByRole('status')).toHaveTextContent('Sessie controleren');
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('laden'));
    const lianderCard = await screen.findByRole('article', { name: 'Liander' });
    expect(within(lianderCard).getByText('Beschikbaar')).toBeInTheDocument();
    expect(within(lianderCard).getByText(/23 \/ 23 \/ 0/)).toBeInTheDocument();
    expect(within(lianderCard).getByText('Vaste EPSG:28992-bbox [210650, 467800, 210850, 468000]')).toBeInTheDocument();
    // knownMaterialPercent is null: niet als 0% tonen.
    const material = within(lianderCard).getByText('Bekend materiaal').nextElementSibling;
    expect(material).toHaveTextContent('n.v.t.');
    expect(within(lianderCard).getByText('Bekende exacte spanning').nextElementSibling).toHaveTextContent('0%');
    expect(within(lianderCard).getByRole('link', { name: 'Liander open data' })).toHaveAttribute('rel', 'noopener noreferrer');

    const stedinCard = screen.getByRole('article', { name: 'Stedin' });
    expect(within(stedinCard).getByText('Niet beschikbaar')).toBeInTheDocument();
    expect(within(stedinCard).getByText(/Stedin-bestanden ontbreken \(map stedin in de datamap/)).toBeInTheDocument();
    expect(within(stedinCard).getByText('Nog geen geslaagde import gepubliceerd')).toBeInTheDocument();
    expect(within(stedinCard).getByText('Eerste 3 actieve records, zonder bbox')).toBeInTheDocument();
    expect(screen.getByText(/niet onderling vergelijkbaar/)).toBeInTheDocument();
  });

  it('toont een lege catalogus als lege toestand', async () => {
    renderApp({ ...authenticated, 'GET /api/v1/sources': () => json({ items: [] }), 'GET /api/v1/insights': () => json(emptyInsights) });
    expect(await screen.findByText('Er zijn geen bronprofielen geconfigureerd.')).toBeInTheDocument();
  });

  it('vraagt zonder sessie om aanmelden en haalt dan geen brongegevens op', async () => {
    const fetch = renderApp({
      'GET /api/v1/auth/me': () => problem(401, 'UNAUTHORIZED'),
      'GET /api/v1/sources': () => json({ items: [liander] }),
    });
    expect(await screen.findByRole('heading', { level: 1, name: 'Aanmelden' })).toBeInTheDocument();
    expect(screen.getByText('Niet aangemeld')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Afmelden' })).not.toBeInTheDocument();
    expect(fetch.mock.calls.map(([path]) => path)).toEqual(['/api/v1/auth/me']);
  });

  it('houdt de pagina over bronnen en beperkingen openbaar', async () => {
    renderApp({ 'GET /api/v1/auth/me': () => problem(401, 'UNAUTHORIZED') }, '/over');
    expect(await screen.findByRole('heading', { level: 1, name: 'Bronnen en beperkingen' })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Aanmelden' })).not.toBeInTheDocument();
    // Bronvermelding is ook zonder aanmelding zichtbaar, met links naar de bronnen en OSM.
    expect(screen.getByRole('heading', { level: 2, name: 'Bronvermelding' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Liander open data' })).toHaveAttribute('href', 'https://www.liander.nl/over-ons/open-data');
    expect(screen.getByRole('link', { name: 'provincie Groningen' })).toHaveAttribute('href', expect.stringContaining('provinciegroningen.nl'));
    expect(screen.getByRole('link', { name: 'open liggingsdata' })).toHaveAttribute('href', expect.stringContaining('stedin.net'));
    expect(screen.getByRole('link', { name: 'OpenStreetMap-bijdragers' })).toHaveAttribute('href', 'https://www.openstreetmap.org/copyright');
  });

  it('toont een veilige fout met trace-ID en kan opnieuw laden', async () => {
    const user = userEvent.setup();
    let calls = 0;
    renderApp({
      ...authenticated,
      'GET /api/v1/sources': () => (++calls === 1 ? problem(503, 'STORAGE_UNAVAILABLE', 'trace-503') : json({ items: [liander] })),
      'GET /api/v1/insights': () => json(emptyInsights),
    });
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('De opslag is tijdelijk niet beschikbaar.');
    expect(alert).toHaveTextContent('trace-503');
    await user.click(within(alert).getByRole('button', { name: 'Opnieuw proberen' }));
    expect(await screen.findByRole('article', { name: 'Liander' })).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('meldt een onbereikbare server', async () => {
    renderWith(new NetUnifyApi(new ApiClient(async () => { throw new TypeError('Failed to fetch'); })), '/');
    expect(await screen.findByRole('alert')).toHaveTextContent('niet bereikbaar');
    expect(await screen.findByText('Sessiestatus onbekend')).toBeInTheDocument();
  });
});
