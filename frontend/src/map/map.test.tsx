import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { routes } from '../App';
import type { AssetFeature, Insights, SnapshotInfo } from '../api/types';
import { SessionProvider } from '../session/SessionContext';
import { emptyInsights, fakeApi, json, liander, problem, stedin, type Handler } from '../test/fakeApi';
import { approxAreaKm2, OPERATORS, toApiBbox, toImportArea, type Bbox, type MapViewProps } from './model';
import { mapLimits } from './useMapData';
import { fileSaver } from '../jobs/Exports';

// jsdom heeft geen WebGL: de echte ArcGIS-kaart wordt vervangen door een nepweergave van hetzelfde contract.
const fake = vi.hoisted(() => ({ extent: [4.9, 52.3, 4.95, 52.33] as [number, number, number, number], fail: false }));
vi.mock('./ArcGisMap', () => ({
  default: (props: MapViewProps) => {
    if (fake.fail) throw new Error('WebGL2 niet beschikbaar');
    const focus = props.focus.kind === 'source' ? `source:${props.focus.operator}`
      : props.focus.kind === 'feature' ? `feature:${props.focus.id}` : 'all';
    return (
      <div data-testid="fake-map">
        <p>kaartfeatures: {props.features.length}</p>
        <p>zichtbaar: {OPERATORS.filter((o) => props.visible[o]).join(',')}</p>
        <p>focus: {focus}</p>
        <p>kaartgebied: {props.bbox?.join(',') ?? 'geen'}</p>
        <button type="button" onClick={() => props.onExtentChange(fake.extent)}>kaart verschoven</button>
        <button type="button" onClick={props.onBasemapUnavailable}>achtergrond faalt</button>
      </div>
    );
  },
}));

const enexis = { ...liander, sourceProfile: 'enexis-mv-sample', operator: 'Enexis', dataset: 'ProvincieGroningen/EnergieEnexis/2',
  mappingVersion: 'enexis-mv-v1', selection: { kind: 'bbox', crs: 'EPSG:28992', bbox: [252500, 608250, 252700, 608450] },
  attribution: { name: 'Provincie Groningen', url: 'https://www.provinciegroningen.nl/' } };
const catalog = () => json({ items: [liander, enexis, { ...stedin, available: true, unavailableReason: null }] });

function snapshot(operator: 'Liander' | 'Enexis' | 'Stedin', extra: Partial<SnapshotInfo> = {}): SnapshotInfo {
  const source = operator === 'Liander' ? liander : operator === 'Enexis' ? enexis : stedin;
  return {
    snapshotId: `snap-${operator}`, jobId: `${operator === 'Liander' ? 'a' : operator === 'Enexis' ? 'b' : 'c'}`.repeat(8) + '-0000-0000-0000-000000000000',
    sourceProfile: source.sourceProfile, operator, voltageClass: operator === 'Liander' ? 'LV' : 'MV',
    mappingVersion: source.mappingVersion, sourceDataset: source.dataset, selection: source.selection,
    retrievedAt: '2026-12-10T09:00:00Z', sourceDate: null, publishedAt: '2026-12-10T09:01:00Z', current: true, ...extra,
  };
}

function feature(id: string, operator: string, extra: Partial<AssetFeature['properties']> = {}): AssetFeature {
  return {
    type: 'Feature', id,
    properties: {
      jobId: 'job', sourceRecordId: `rec-${id}`, operator, sourceDataset: 'ds', mappingVersion: 'm1', discipline: 'electricity',
      assetType: 'cable', voltageClass: operator === 'Liander' ? 'LV' : 'MV', voltageKv: null, material: null, ...extra,
    },
    geometry: { type: 'MultiLineString', coordinates: [[[5.89, 52.06], [5.891, 52.061]]] },
  };
}

function collection(features: AssetFeature[], snapshots: SnapshotInfo[], nextCursor: string | null = null) {
  return {
    type: 'FeatureCollection',
    metadata: { crs: 'EPSG:4326', geometry: 'full', bboxMode: null, limit: 1000, returned: features.length, nextCursor, filters: {}, snapshots },
    features,
  };
}

const next = (cursor: string) => ({ Link: `</api/v1/assets?limit=1000&cursor=${cursor}>; rel="next"` });

const twoSources = [snapshot('Liander'), snapshot('Enexis')];

const insights: Insights = {
  filters: {}, snapshots: twoSources,
  importQuality: [{
    snapshotId: 'snap-Liander', jobId: twoSources[0]!.jobId, sourceProfile: 'liander-lv-sample', operator: 'Liander',
    read: 23, accepted: 21, quarantined: 2, acceptedPercent: 91.3, quarantinedPercent: 8.7,
    quarantineReasons: [{ reasonCode: 'SOURCE_ID_DUPLICATE', count: 2 }],
    sourceIdsPresent: 23, sourceIdsPresentPercent: 100, extraDuplicateOccurrences: 1, duplicateRejectedRecords: 2,
    geometriesUsable: null, geometriesUsablePercent: null, knownVoltageKv: 0, knownVoltageKvPercent: 0,
    knownMaterial: 21, knownMaterialPercent: 100, notes: [{ field: 'geometriesUsablePercent', code: 'NOT_MEASURED' }],
  }],
  selection: {
    assetCount: 3, fullGeometryLengthMeters: 1834.5,
    operators: [{ value: 'Liander', count: 2, percent: 66.67 }, { value: 'Enexis', count: 1, percent: 33.33 }],
    voltageClasses: [{ value: 'LV', count: 2, percent: 66.67 }, { value: 'MV', count: 1, percent: 33.33 }],
    voltageKv: [{ voltageKv: null, count: 3, percent: 100 }],
    materials: [{ value: 'XLPE', count: 2, percent: 66.67 }, { value: null, count: 1, percent: 33.33 }],
    notes: [],
  },
  density: {
    combined: { snapshotId: null, sourceProfile: null, clippedLengthMeters: null, areaKm2: null, metersPerKm2: null, area: null, nullReason: 'MULTIPLE_SOURCE_AREAS' },
    bySource: [
      { snapshotId: 'snap-Liander', sourceProfile: 'liander-lv-sample', clippedLengthMeters: 100, areaKm2: 0.04, metersPerKm2: 2500,
        area: { kind: 'sourceSelection', crs: 'EPSG:28992', sourceBbox: [210650, 467800, 210850, 468000], requestBbox: null }, nullReason: null },
      { snapshotId: 'snap-Enexis', sourceProfile: 'enexis-mv-sample', clippedLengthMeters: null, areaKm2: null, metersPerKm2: null, area: null, nullReason: 'AREA_OUTSIDE_SOURCE_SELECTION' },
    ],
  },
  notes: ['SELECTIONS_NOT_COMPARABLE'],
};

const features = [feature('f1', 'Liander', { material: 'XLPE' }), feature('f2', 'Liander', { material: 'XLPE', voltageKv: 0.4 }), feature('f3', 'Enexis')];

function handlers(extra: Record<string, Handler> = {}): Record<string, Handler> {
  return {
    'GET /api/v1/auth/me': () => json({ userName: 'analist', role: 'Analyst' }),
    'GET /api/v1/sources': catalog,
    'GET /api/v1/assets': () => json(collection(features, twoSources)),
    'GET /api/v1/insights': () => json(insights),
    ...extra,
  };
}

function renderMap(path = '/kaart', extra: Record<string, Handler> = {}) {
  const { api, fetch } = fakeApi(handlers(extra));
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  render(<SessionProvider api={api}><RouterProvider router={router} /></SessionProvider>);
  return { fetch, router };
}

const urls = (fetch: ReturnType<typeof renderMap>['fetch'], path: string) =>
  fetch.mock.calls.map(([url]) => url).filter((url) => url.split('?')[0] === path);

const saved = { ...mapLimits };
afterEach(() => { Object.assign(mapLimits, saved); fake.fail = false; fake.extent = [4.9, 52.3, 4.95, 52.33]; });

describe('kaart: bronlagen en metadata', () => {
  it('toont drie bronlagen met aantallen, bronversies en attributie', async () => {
    renderMap();
    expect(await screen.findByText('kaartfeatures: 3')).toBeInTheDocument();
    const layers = screen.getByRole('group', { name: 'Bronlagen' });
    const items = within(layers).getAllByRole('listitem');
    expect(items[0]).toHaveTextContent('Liander');
    expect(items[0]).toHaveTextContent('2 assets');
    expect(items[1]).toHaveTextContent('1 assets');
    expect(items[2]).toHaveTextContent('geen gepubliceerde import binnen deze filters');
    expect(within(items[2]!).queryByRole('button')).not.toBeInTheDocument();

    const card = screen.getByRole('article', { name: 'Bron Liander' });
    expect(card).toHaveTextContent('Liander_Open_Data_Elektra/112');
    expect(card).toHaveTextContent('liander-lv-v1');
    expect(card).toHaveTextContent('Vaste EPSG:28992-bbox [210650, 467800, 210850, 468000]');
    expect(card).toHaveTextContent('onbekend (niet door de bron geleverd)');
    expect(card).toHaveTextContent('Huidige publicatie');
    expect(within(card).getByRole('link', { name: 'Liander open data' })).toHaveAttribute('href', liander.attribution.url);
    expect(screen.getByRole('link', { name: 'OpenStreetMap-bijdragers' })).toBeInTheDocument();
    expect(screen.getByText(/Geen KLIC en geen informatie voor graafveiligheid\. *$/, { selector: '.attribution' })).toBeInTheDocument();
  });

  it('laadt alle assetpagina\'s via de Link-header met één snapshotvector', async () => {
    const { fetch } = renderMap('/kaart', {
      'GET /api/v1/assets': (_init, url) => {
        if (url.includes('cursor=c2')) return json(collection([features[2]!], twoSources));
        return json(collection(features.slice(0, 2), twoSources, 'c2'), 200, next('c2'));
      },
    });
    expect(await screen.findByText('kaartfeatures: 3')).toBeInTheDocument();
    expect(urls(fetch, '/api/v1/assets')).toEqual(['/api/v1/assets?limit=1000', '/api/v1/assets?limit=1000&cursor=c2']);
    expect(screen.queryByText(/er zijn er meer/)).not.toBeInTheDocument();
  });

  it('stopt bij de paginagrens en meldt dat de kaart is afgekapt', async () => {
    mapLimits.maxPages = 2;
    let page = 0;
    const { fetch } = renderMap('/kaart', {
      'GET /api/v1/assets': () => { page++; return json(collection([feature(`p${page}`, 'Liander')], twoSources, 'c'), 200, next(`c${page}`)); },
    });
    expect(await screen.findByText(/De kaart toont de eerste 2.000 assets; er zijn er meer/)).toBeInTheDocument();
    expect(urls(fetch, '/api/v1/assets')).toHaveLength(2);
    expect(screen.getByText('kaartfeatures: 2')).toBeInTheDocument();
  });

  it('schakelt lagen, zoomt per bron en toont een asset vanuit de tabel', async () => {
    const user = userEvent.setup();
    renderMap();
    await screen.findByText('kaartfeatures: 3');
    await user.click(screen.getByRole('checkbox', { name: /Enexis/ }));
    expect(screen.getByText('zichtbaar: Liander,Stedin')).toBeInTheDocument();
    expect(screen.getByText(/Assets als tabel \(2 zichtbaar van 3\)/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Zoom naar Liander' }));
    expect(screen.getByText('focus: source:Liander')).toBeInTheDocument();
    await user.click(screen.getByText(/Assets als tabel/));
    const row = screen.getByRole('cell', { name: 'rec-f2' }).closest('tr')!;
    expect(row).toHaveTextContent('Laagspanning (LS)');
    expect(within(screen.getByRole('cell', { name: 'rec-f1' }).closest('tr')!).getByText('onbekend')).toBeInTheDocument();
    await user.click(within(row).getByRole('button', { name: 'Toon op kaart: Liander rec-f2' }));
    expect(screen.getByText('focus: feature:f2')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Zoom naar alle lagen' }));
    expect(screen.getByText('focus: all')).toBeInTheDocument();
  });

  it('meldt een onbereikbare achtergrond en houdt de eigen lagen', async () => {
    const user = userEvent.setup();
    renderMap();
    await screen.findByText('kaartfeatures: 3');
    await user.click(screen.getByRole('button', { name: 'achtergrond faalt' }));
    expect(screen.getByText(/achtergrondkaart \(OpenStreetMap\) is niet bereikbaar/)).toBeInTheDocument();
    expect(screen.getByText('kaartfeatures: 3')).toBeInTheDocument();
  });

  it('houdt tabel en inzichten bruikbaar als de kaart niet kan laden', async () => {
    fake.fail = true;
    vi.spyOn(console, 'error').mockImplementation(() => {});
    renderMap();
    expect(await screen.findByText(/kaart kan in deze browser niet worden geladen/)).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Inzichten' })).toBeInTheDocument();
    expect(screen.getByText(/Assets als tabel \(3 zichtbaar van 3\)/)).toBeInTheDocument();
  });
});

describe('kaart: filters en gebied', () => {
  it('stuurt dezelfde filters naar assets en inzichten en verzamelt materiaalwaarden', async () => {
    const user = userEvent.setup();
    const { fetch, router } = renderMap();
    await screen.findByText('kaartfeatures: 3');
    await user.selectOptions(screen.getByLabelText('Spanningsklasse'), 'LV');
    await waitFor(() => expect(router.state.location.search).toBe('?voltageClass=LV'));
    await user.selectOptions(screen.getByLabelText('Materiaal'), 'XLPE');
    await waitFor(() => expect(urls(fetch, '/api/v1/insights').at(-1)).toBe('/api/v1/insights?voltageClass=LV&material=XLPE'));
    expect(urls(fetch, '/api/v1/assets').at(-1)).toBe('/api/v1/assets?voltageClass=LV&material=XLPE&limit=1000');
    await user.selectOptions(screen.getByLabelText('Bron'), 'Enexis');
    await waitFor(() => expect(urls(fetch, '/api/v1/assets').at(-1)).toBe('/api/v1/assets?operator=Enexis&voltageClass=LV&material=XLPE&limit=1000'));
  });

  it('negeert onbekende filterwaarden uit de URL', async () => {
    const { fetch } = renderMap('/kaart?operator=Tennet&voltageClass=HV&bbox=1,2,3,4&jobId=x');
    await screen.findByText('kaartfeatures: 3');
    expect(urls(fetch, '/api/v1/assets')).toEqual(['/api/v1/assets?limit=1000']);
  });

  it('gebruikt de kaartuitsnede als gebied, weigert te grote gebieden en wist het gebied', async () => {
    const user = userEvent.setup();
    const { fetch } = renderMap();
    await screen.findByText('kaartfeatures: 3');
    const use = screen.getByRole('button', { name: 'Gebruik huidige kaartuitsnede' });
    expect(use).toBeDisabled();
    fake.extent = [4.5, 52, 5, 52.4];
    await user.click(screen.getByRole('button', { name: 'kaart verschoven' }));
    await user.click(use);
    expect(screen.getByRole('alert')).toHaveTextContent('maximaal 0,1 graad per zijde');
    fake.extent = [4.9000004, 52.3, 4.95, 52.33];
    await user.click(screen.getByRole('button', { name: 'kaart verschoven' }));
    await user.click(use);
    await waitFor(() => expect(urls(fetch, '/api/v1/insights').at(-1)).toBe('/api/v1/insights?bbox=4.900001%2C52.300000%2C4.950000%2C52.330000'));
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(await screen.findByText('kaartgebied: 4.900001,52.3,4.95,52.33')).toBeInTheDocument();
    expect(screen.getByText('4.900001,52.300000,4.950000,52.330000')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Gebied wissen' }));
    await waitFor(() => expect(urls(fetch, '/api/v1/insights').at(-1)).toBe('/api/v1/insights'));
  });

  it('meldt nul assets in een gebied en geen publicatie', async () => {
    renderMap('/kaart?bbox=4.900000,52.300000,4.950000,52.330000', {
      'GET /api/v1/assets': () => json(collection([], [])),
      'GET /api/v1/insights': () => json(emptyInsights),
    });
    expect(await screen.findByText('Geen assets voor deze filters in dit gebied.')).toBeInTheDocument();
    expect(screen.getByText('Er is voor deze filters nog geen geslaagde import gepubliceerd.')).toBeInTheDocument();
    expect(screen.getByText('Geen gepubliceerde import binnen deze filters.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Zoom naar alle lagen' })).toBeDisabled();
    expect(screen.getByText(/Gezamenlijk:/)).toHaveTextContent('geen gepubliceerde import gekozen');
  });

  it('toont een historische poging en meldt een niet-geslaagde poging veilig', async () => {
    const id = '33333333-3333-3333-3333-333333333333';
    const { fetch } = renderMap(`/kaart?jobId=${id}`, {
      'GET /api/v1/assets': () => problem(409, 'RESULT_NOT_AVAILABLE'),
    });
    expect(await screen.findByRole('alert')).toHaveTextContent('geen resultaat beschikbaar');
    expect(screen.getByRole('link', { name: id })).toHaveAttribute('href', `/jobs/${id}`);
    expect(urls(fetch, '/api/v1/assets')[0]).toBe(`/api/v1/assets?jobId=${id}&limit=1000`);
  });

  it('meldt een ontbrekende sessie', async () => {
    renderMap('/kaart', { 'GET /api/v1/assets': () => problem(401, 'UNAUTHORIZED') });
    expect(await screen.findByText('Uw sessie is verlopen of beëindigd. Meld u opnieuw aan.')).toBeInTheDocument();
  });

  it('meldt een publicatiewissel tussen kaart en inzichten', async () => {
    renderMap('/kaart', { 'GET /api/v1/insights': () => json({ ...insights, snapshots: [snapshot('Liander', { snapshotId: 'nieuw' }), twoSources[1]] }) });
    expect(await screen.findByText(/Tijdens het laden is een nieuwe import gepubliceerd/)).toBeInTheDocument();
  });
});

describe('kaart: export per bronversie', () => {
  it('downloadt de volledige import van de getoonde publicatie', async () => {
    const user = userEvent.setup();
    const save = vi.spyOn(fileSaver, 'save').mockImplementation(() => {});
    const jobId = twoSources[0]!.jobId;
    const { fetch } = renderMap('/kaart', {
      [`GET /api/v1/jobs/${jobId}/exports/assets`]: () => new Response('{"type":"FeatureCollection","features":[]}', {
        status: 200, headers: { 'Content-Type': 'application/geo+json', 'Content-Disposition': `attachment; filename="netunify-${jobId}.geojson"` },
      }),
    });
    const card = await screen.findByRole('article', { name: 'Bron Liander' });
    expect(card).toHaveTextContent('Bevat de volledige import, niet alleen de lijnen binnen de huidige filters.');
    await user.click(within(card).getByRole('button', { name: 'GeoJSON van deze import' }));
    expect(await within(card).findByText(`netunify-${jobId}.geojson`)).toBeInTheDocument();
    expect(urls(fetch, `/api/v1/jobs/${jobId}/exports/assets`)).toHaveLength(1);
    expect(save).toHaveBeenCalledTimes(1);
  });
});

describe('inzichten', () => {
  it('toont mix, null met reden en importkwaliteit van de volledige import', async () => {
    renderMap();
    const panel = (await screen.findByRole('heading', { name: 'Inzichten' })).closest('section')!;
    expect(panel).toHaveTextContent('De gekozen bronnen hebben verschillende gebieden en spanningsniveaus');
    expect(panel).toHaveTextContent('3 geaccepteerde assets, samen 1,83 km lijnlengte');
    const materials = within(panel).getByRole('table', { name: 'Materiaal' });
    expect(within(materials).getByRole('row', { name: /onbekend 1 33,33%/ })).toBeInTheDocument();
    const kv = within(panel).getByRole('table', { name: 'Exacte spanning (kV)' });
    expect(within(kv).getByRole('row', { name: /onbekend 3 100%/ })).toBeInTheDocument();
    expect(within(panel).getByRole('table', { name: 'Spanningsklasse' })).toHaveTextContent('Laagspanning (LS)');
    expect(panel).toHaveTextContent('Gezamenlijk: n.v.t.: meerdere bronnen met verschillende gebieden');
    const density = within(panel).getByRole('table', { name: 'Dichtheid per bron' });
    expect(within(density).getByRole('row', { name: /Liander 2\.500 m\/km² 100 m 0,04 km²/ })).toBeInTheDocument();
    expect(within(density).getByRole('row', { name: /Enexis/ })).toHaveTextContent('buiten de importselectie');
    const quality = within(panel).getByRole('article', { name: 'Liander' });
    expect(quality).toHaveTextContent('23 / 21 / 2');
    expect(quality).toHaveTextContent('Bruikbare geometrieniet gemeten');
    expect(quality).toHaveTextContent('Bekende exacte spanning0%');
    expect(quality).toHaveTextContent('Bron-ID komt meer dan eens voor: 2');
  });

  it('toont noemer nul als n.v.t. en het materiaalfilter met uitleg', async () => {
    renderMap('/kaart?material=XLPE', {
      'GET /api/v1/insights': () => json({
        ...insights,
        notes: ['SELECTIONS_NOT_COMPARABLE', 'IMPORT_QUALITY_COVERS_FULL_IMPORT'],
        selection: { ...insights.selection, assetCount: 0, fullGeometryLengthMeters: 0, operators: [], voltageClasses: [], voltageKv: [], materials: [],
          notes: [{ field: 'percent', code: 'ZERO_DENOMINATOR' }, { field: 'materials', code: 'MATERIAL_FILTER_EXCLUDES_UNKNOWN' }] },
      }),
    });
    const panel = (await screen.findByRole('heading', { name: 'Inzichten' })).closest('section')!;
    expect(panel).toHaveTextContent('Importkwaliteit geldt voor de volledige import');
    expect(panel).toHaveTextContent('Percentages: n.v.t.: de noemer is nul');
    expect(panel).toHaveTextContent('Materiaalmix: Het materiaalfilter laat assets met onbekend materiaal weg.');
    expect(within(panel).getByRole('table', { name: 'Materiaal' })).toHaveTextContent('Geen assets');
  });
});

describe('bbox-hulp', () => {
  it('rondt naar binnen af en weigert ongeldige gebieden', () => {
    expect(toApiBbox([4.1234561, 52.0000001, 4.2, 52.05])).toEqual({ ok: true, bbox: [4.123457, 52.000001, 4.2, 52.05] });
    expect(toApiBbox([4, 52, 4.1000001, 52.05]).ok).toBe(true);
    expect(toApiBbox([4, 52, 4.2, 52.05])).toEqual({ ok: false, reason: 'TOO_LARGE' });
    expect(toApiBbox([2.95, 52, 3.0, 52.05])).toEqual({ ok: false, reason: 'OUTSIDE' });
    expect(toApiBbox([5, 52, 4, 52.05] as Bbox)).toEqual({ ok: false, reason: 'INVALID' });
    expect(toApiBbox([Number.NaN, 52, 4, 52.05])).toEqual({ ok: false, reason: 'INVALID' });
  });
});


describe('kaart: gebied importeren (B06)', () => {
  const limits = { maxAreaKm2: 25, maxRecords: 5000 };
  const areaSelection = { kind: 'area', crs: 'EPSG:28992', maxAreaKm2: 25, maxRecords: 5000 };
  const lianderArea = { ...liander, sourceProfile: 'liander-lv-gebied', selection: areaSelection, areaSelection: true, areaLimits: limits };
  const enexisArea = { ...enexis, sourceProfile: 'enexis-mv-gebied', selection: areaSelection, areaSelection: true, areaLimits: limits };
  const stedinArea = { ...stedin, sourceProfile: 'stedin-mv-gebied', selection: areaSelection, areaSelection: true, areaLimits: limits };
  const JOB = '33333333-3333-3333-3333-333333333333';
  const admin = (post: Handler, extra: Record<string, Handler> = {}): Record<string, Handler> => ({
    'GET /api/v1/auth/me': () => json({ userName: 'beheerder', role: 'Admin' }),
    'GET /api/v1/auth/csrf': () => json({ token: 'csrf' }),
    'GET /api/v1/sources': () => json({ items: [liander, enexis, stedin, lianderArea, enexisArea, stedinArea] }),
    'POST /api/v1/jobs': post,
    [`GET /api/v1/jobs/${JOB}`]: () => json({
      jobId: JOB, operator: 'Liander', dataset: liander.dataset, status: 'queued', submittedAt: '2026-12-11T10:00:00Z',
      counts: null, sourceProfile: 'liander-lv-gebied', discipline: 'electricity',
      selection: { kind: 'bbox', crs: 'EPSG:28992', bbox: [120000, 480000, 123400, 483300] }, mappingVersion: 'liander-lv-v1',
      startedAt: null, finishedAt: null, retryOf: null, cancelRequested: false, countsAreFinal: false, errorCode: null, resultAvailable: false,
    }),
    [`GET /api/v1/jobs/${JOB}/audit`]: () => json({ items: [], nextCursor: null }),
    ...extra,
  });
  const posts = (fetch: ReturnType<typeof renderMap>['fetch']) =>
    fetch.mock.calls.filter(([url, init]) => init?.method === 'POST' && url === '/api/v1/jobs');

  it('is er niet voor een Analyst', async () => {
    renderMap('/kaart', { 'GET /api/v1/sources': () => json({ items: [liander, lianderArea] }) });
    expect(await screen.findByText('kaartfeatures: 3')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Importeer dit gebied' })).not.toBeInTheDocument();
  });

  it('importeert de kaartuitsnede voor één bron en opent de job', async () => {
    const user = userEvent.setup();
    const { fetch, router } = renderMap('/kaart', admin(() => json({ jobId: JOB }, 202)));
    const panel = (await screen.findByRole('heading', { name: 'Importeer dit gebied' })).closest('section')!;
    expect(panel).toHaveTextContent('Maximaal 25 km² en 5000 lijnen per import');
    expect(within(panel).getByRole('button', { name: 'Importeer Stedin' })).toBeDisabled();
    expect(panel).toHaveTextContent('Niet beschikbaar: Stedin');
    await user.click(screen.getByRole('button', { name: 'kaart verschoven' }));
    expect(panel).toHaveTextContent('Huidige uitsnede: ongeveer 11,3 km²');
    await user.click(within(panel).getByRole('button', { name: 'Importeer Liander' }));
    await waitFor(() => expect(router.state.location.pathname).toBe(`/jobs/${JOB}`));
    const sent = posts(fetch);
    expect(sent).toHaveLength(1);
    expect(JSON.parse(String(sent[0]![1]!.body))).toEqual({
      sourceProfile: 'liander-lv-gebied', mappingVersion: 'liander-lv-v1', bbox: [4.9, 52.3, 4.95, 52.33],
    });
    expect(new Headers(sent[0]![1]!.headers).get('Idempotency-Key')).toMatch(/^[0-9a-f-]{36}$/);
    expect(await screen.findByText(/Gekozen EPSG:28992-bbox \[120000, 480000, 123400, 483300\]/)).toBeInTheDocument();
  });

  it('blokkeert een te groot gebied zonder aanvraag', async () => {
    const user = userEvent.setup();
    fake.extent = [4.9, 52.3, 5.0, 52.4];
    const { fetch } = renderMap('/kaart', admin(() => json({ jobId: JOB }, 202)));
    const panel = (await screen.findByRole('heading', { name: 'Importeer dit gebied' })).closest('section')!;
    await user.click(screen.getByRole('button', { name: 'kaart verschoven' }));
    expect(within(panel).getByRole('alert')).toHaveTextContent('Zoom verder in');
    expect(within(panel).getByRole('button', { name: 'Importeer Liander' })).toBeDisabled();
    expect(posts(fetch)).toHaveLength(0);
  });

  it('hergebruikt de sleutel na een netwerkfout en toont een weigering van de server', async () => {
    const user = userEvent.setup();
    let attempt = 0;
    const { fetch } = renderMap('/kaart', admin(() => {
      attempt++;
      if (attempt === 1) throw new TypeError('Failed to fetch');
      return problem(400, 'AREA_TOO_LARGE');
    }));
    const panel = (await screen.findByRole('heading', { name: 'Importeer dit gebied' })).closest('section')!;
    await user.click(screen.getByRole('button', { name: 'kaart verschoven' }));
    await user.click(within(panel).getByRole('button', { name: 'Importeer Enexis' }));
    expect(await within(panel).findByText(/veilig opnieuw verzenden/)).toBeInTheDocument();
    await user.click(within(panel).getByRole('button', { name: 'Importeer Enexis' }));
    expect(await within(panel).findByText(/groter dan 25 km²/)).toBeInTheDocument();
    await user.click(within(panel).getByRole('button', { name: 'Importeer Enexis' }));
    await waitFor(() => expect(posts(fetch)).toHaveLength(3));
    const keys = posts(fetch).map(([, init]) => new Headers(init!.headers).get('Idempotency-Key'));
    expect(keys[0]).toBe(keys[1]);
    expect(keys[2]).not.toBe(keys[1]);
  });

  it('toont vaste selectie en gekozen gebied van één bron naast elkaar, met overlapmelding', async () => {
    const area = snapshot('Liander', {
      snapshotId: 'snap-area', jobId: JOB, sourceProfile: 'liander-lv-gebied',
      selection: { kind: 'bbox', crs: 'EPSG:28992', bbox: [120000, 480000, 123400, 483300] },
    });
    renderMap('/kaart', {
      'GET /api/v1/sources': () => json({ items: [liander, enexis, lianderArea] }),
      'GET /api/v1/assets': () => json(collection([...features, feature('f4', 'Liander')], [...twoSources, area])),
      'GET /api/v1/insights': () => json({ ...insights, notes: ['SELECTIONS_MAY_OVERLAP'] }),
    });
    const card = await screen.findByRole('article', { name: 'Bron Liander (gebied)' });
    expect(card).toHaveTextContent('Gekozen EPSG:28992-bbox [120000, 480000, 123400, 483300]');
    expect(screen.getByRole('article', { name: 'Bron Liander' })).toHaveTextContent('Vaste EPSG:28992-bbox');
    const layers = within(screen.getByRole('group', { name: 'Bronlagen' })).getAllByRole('listitem');
    expect(layers[0]).toHaveTextContent('3 assets');
    expect(screen.getByText(/meerdere imports gepubliceerd/)).toBeInTheDocument();
  });
});

describe('importgebied-hulp', () => {
  it('schat de oppervlakte en weigert te groot, buiten NL of ongeldig', () => {
    expect(approxAreaKm2([4.9, 52.3, 4.95, 52.33])).toBeCloseTo(11.3, 1);
    expect(toImportArea([4.9, 52.3, 4.95, 52.33], 25)).toMatchObject({ ok: true, bbox: [4.9, 52.3, 4.95, 52.33] });
    expect(toImportArea([4.9, 52.3, 5.0, 52.4], 25)).toMatchObject({ ok: false, reason: 'TOO_LARGE' });
    // Net onder 25 km² volgens de schatting valt binnen de marge voor de grotere RD-omhullende.
    expect(toImportArea([5, 52, 5.0725, 52.0442], 25)).toMatchObject({ ok: false, reason: 'TOO_LARGE' });
    expect(toImportArea([2.9, 52, 2.95, 52.03], 25)).toMatchObject({ ok: false, reason: 'OUTSIDE' });
    // Uitgezoomd tot over de landsgrens: eerst 'zoom verder in'.
    expect(toImportArea([2, 50, 9, 54], 25)).toMatchObject({ ok: false, reason: 'TOO_LARGE' });
    expect(toImportArea([5, 52, 4.9, 52.03], 25)).toMatchObject({ ok: false, reason: 'INVALID', km2: null });
  });
});
