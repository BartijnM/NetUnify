import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import type { AssetFeature, AssetFilters, SnapshotInfo, SourceItem } from '../api/types';
import { Empty, ErrorMessage, Loading } from '../components/Status';
import { formatCount, formatDateTime, formatSelection, isAreaProfile } from '../format';
import { ExportButton } from '../jobs/Exports';
import { hasRole, useSession } from '../session/SessionContext';
import { AreaImport } from './AreaImport';
import { InsightsPanel } from './InsightsPanel';
import { MapPanel } from './MapPanel';
import {
  formatBbox, layerStyle, OPERATORS, readFilters, toApiBbox, voltageClassLabels,
  type Bbox, type FocusTarget, type MapFocus, type Operator,
} from './model';
import { mapLimits, useMapData, type MapData } from './useMapData';

const allVisible: Record<Operator, boolean> = { Liander: true, Enexis: true, Stedin: true };

const bboxProblems = {
  TOO_LARGE: 'Zoom verder in: een gebied mag maximaal 0,1 graad per zijde zijn (ongeveer 7 × 11 km).',
  OUTSIDE: 'De kaartuitsnede ligt (deels) buiten het demogebied Nederland.',
  INVALID: 'De kaartuitsnede is geen geldig gebied.',
};

export function MapPage() {
  const { api, session } = useSession();
  const [params, setParams] = useSearchParams();
  const filters = useMemo(() => readFilters(params), [params]);
  const { state, reload } = useMapData(api, filters);

  const [visible, setVisible] = useState(allVisible);
  const [focus, setFocus] = useState<MapFocus>({ key: 0, kind: 'all' });
  const [extent, setExtent] = useState<Bbox | null>(null);
  const [areaProblem, setAreaProblem] = useState<string | null>(null);
  const [basemapUnavailable, setBasemapUnavailable] = useState(false);
  const [materials, setMaterials] = useState<string[]>([]);
  const focusKey = useRef(0);

  const zoom = useCallback((next: FocusTarget) => {
    focusKey.current += 1;
    setFocus({ ...next, key: focusKey.current });
  }, []);

  // Nieuwe gegevens: kaart naar alle lagen; bekende materialen verzamelen voor het filter.
  const data = state.status === 'success' ? state.data : null;
  useEffect(() => {
    if (!data) return;
    zoom({ kind: 'all' });
    const seen = data.insights.selection.materials.map((m) => m.value).filter((v): v is string => v !== null);
    setMaterials((current) => [...new Set([...current, ...seen])].sort((a, b) => a.localeCompare(b, 'nl')));
  }, [data, zoom]);

  const setFilter = (name: keyof AssetFilters, value: string | null) => {
    const next = new URLSearchParams(params);
    if (value) next.set(name, value); else next.delete(name);
    setParams(next);
  };

  const applyExtent = () => {
    if (!extent) return;
    const check = toApiBbox(extent);
    if (!check.ok) { setAreaProblem(bboxProblems[check.reason]); return; }
    setAreaProblem(null);
    setFilter('bbox', formatBbox(check.bbox));
  };

  const shown = useMemo(
    () => data?.features.filter((f) => visible[f.properties.operator as Operator] ?? true) ?? [],
    [data, visible]);

  return (
    <section aria-labelledby="map-title" className="map-page">
      <h1 id="map-title">Kaart en inzichten</h1>
      <p className="lead">
        Gepubliceerde lijnen van de vaste bronselecties en van zelf geïmporteerde gebieden, met filters en
        kwaliteitsinzichten. De selecties verschillen in gebied en spanningsniveau en vormen geen volledig net.
      </p>

      {filters.jobId && (
        <p className="notice">
          Historische poging <Link to={`/jobs/${filters.jobId}`}><code>{filters.jobId}</code></Link>.{' '}
          <button type="button" className="link-button" onClick={() => setFilter('jobId', null)}>Toon de huidige publicatie</button>
        </p>
      )}

      <form className="filters map-filters" aria-label="Kaartfilters" onSubmit={(e) => e.preventDefault()}>
        <label>
          Bron
          <select value={filters.operator ?? ''} onChange={(e) => setFilter('operator', e.target.value)}>
            <option value="">Alle bronnen</option>
            {OPERATORS.map((o) => <option key={o} value={o}>{o}</option>)}
          </select>
        </label>
        <label>
          Spanningsklasse
          <select value={filters.voltageClass ?? ''} onChange={(e) => setFilter('voltageClass', e.target.value)}>
            <option value="">Alle klassen</option>
            <option value="LV">{voltageClassLabels.LV}</option>
            <option value="MV">{voltageClassLabels.MV}</option>
          </select>
        </label>
        <label>
          Materiaal
          <select value={filters.material ?? ''} onChange={(e) => setFilter('material', e.target.value)}>
            <option value="">Alle materialen (ook onbekend)</option>
            {[...new Set([...materials, ...(filters.material ? [filters.material] : [])])].map((m) => (
              <option key={m} value={m}>{m}</option>
            ))}
          </select>
        </label>
      </form>

      <fieldset className="panel area">
        <legend>Gebied</legend>
        <p>
          {filters.bbox
            ? <>Gekozen gebied (WGS84 west, zuid, oost, noord): <code>{formatBbox(filters.bbox)}</code></>
            : 'Geen gebied gekozen: de volledige vaste importselecties.'}
        </p>
        <p className="muted small">
          Een gebied selecteert lijnen die het raken; de lijnen worden niet afgeknipt. Dichtheid telt alleen het deel binnen
          de importselectie van de bron.
        </p>
        <div className="actions">
          <button type="button" onClick={applyExtent} disabled={extent === null}>Gebruik huidige kaartuitsnede</button>
          {filters.bbox && (
            <button type="button" className="secondary" onClick={() => { setAreaProblem(null); setFilter('bbox', null); }}>
              Gebied wissen
            </button>
          )}
        </div>
        {areaProblem && <p className="status status-error" role="alert">{areaProblem}</p>}
      </fieldset>

      {state.status === 'loading' && <Loading label="Kaartgegevens laden…" />}
      {state.status === 'error' && <ErrorMessage error={state.error} onRetry={reload} />}

      <div className="map-layout">
        <div className="map-column">
          <MapPanel
            features={data?.features ?? []}
            visible={visible}
            focus={focus}
            bbox={filters.bbox ?? null}
            onExtentChange={setExtent}
            onBasemapUnavailable={() => setBasemapUnavailable(true)}
          />
          <p className="muted small attribution">
            Achtergrond © <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener noreferrer">OpenStreetMap-bijdragers</a>.
            {' '}Lijnen: open data van de netbeheerders (zie bronnen). Geen KLIC en geen informatie voor graafveiligheid.
          </p>
          {basemapUnavailable && (
            <p className="notice" role="status">
              De achtergrondkaart (OpenStreetMap) is niet bereikbaar. De eigen bronlagen blijven zichtbaar.
            </p>
          )}
        </div>
        {data && (
          <Layers data={data} visible={visible} onToggle={(o) => setVisible((v) => ({ ...v, [o]: !v[o] }))} onZoom={zoom} />
        )}
      </div>

      {data && (
        <>
          {data.truncated && (
            <p className="notice" role="status">
              De kaart toont de eerste {formatCount(mapLimits.pageSize * mapLimits.maxPages)} assets; er zijn er meer. De
              inzichten gelden wel voor de hele selectie.
            </p>
          )}
          {data.snapshotMismatch && (
            <p className="notice" role="status">
              Tijdens het laden is een nieuwe import gepubliceerd: kaart en inzichten lezen mogelijk een andere versie.{' '}
              <button type="button" className="link-button" onClick={reload}>Opnieuw laden</button>
            </p>
          )}
          {hasRole(session, 'Admin') && <AreaImport sources={data.catalog.items} extent={extent} />}
          {data.features.length === 0
            ? <Empty>Geen assets voor deze filters{filters.bbox ? ' in dit gebied' : ''}.</Empty>
            : <AssetTable features={shown} total={data.features.length} onShow={(id) => zoom({ kind: 'feature', id })} />}
          <Sources snapshots={data.snapshots} catalog={data.catalog.items} />
          <InsightsPanel insights={data.insights} />
        </>
      )}
    </section>
  );
}

function Swatch({ operator }: { operator: Operator }) {
  const style = layerStyle[operator];
  return (
    <svg width="28" height="10" aria-hidden="true" className="swatch">
      <line x1="1" y1="5" x2="27" y2="5" stroke={style.color} strokeWidth="3"
        strokeDasharray={style.dashArray || undefined} />
    </svg>
  );
}

function Layers({ data, visible, onToggle, onZoom }: {
  data: MapData; visible: Record<Operator, boolean>;
  onToggle: (operator: Operator) => void; onZoom: (focus: FocusTarget) => void;
}) {
  const counts = new Map<string, number>();
  for (const f of data.features) counts.set(f.properties.operator, (counts.get(f.properties.operator) ?? 0) + 1);
  return (
    <fieldset className="panel layers">
      <legend>Bronlagen</legend>
      <ul>
        {OPERATORS.map((operator) => {
          const count = counts.get(operator) ?? 0;
          const published = data.snapshots.some((s) => s.operator === operator);
          return (
            <li key={operator}>
              <label>
                <input type="checkbox" checked={visible[operator]} onChange={() => onToggle(operator)} />
                <Swatch operator={operator} /> {operator}
              </label>
              <span className="muted small">
                {published ? `${formatCount(count)} assets` : 'geen gepubliceerde import binnen deze filters'}
              </span>
              {count > 0 && (
                <button type="button" className="secondary small" onClick={() => onZoom({ kind: 'source', operator })}
                  aria-label={`Zoom naar ${operator}`}>
                  Zoom
                </button>
              )}
            </li>
          );
        })}
      </ul>
      <button type="button" className="secondary" onClick={() => onZoom({ kind: 'all' })}
        disabled={data.features.length === 0}>Zoom naar alle lagen</button>
    </fieldset>
  );
}

function AssetTable({ features, total, onShow }: { features: AssetFeature[]; total: number; onShow: (id: string) => void }) {
  return (
    <details className="panel asset-table">
      <summary>Assets als tabel ({formatCount(features.length)} zichtbaar van {formatCount(total)})</summary>
      <div className="table-wrap">
        <table className="data-table">
          <thead>
            <tr>
              <th scope="col">Bron</th><th scope="col">Bronrecord</th><th scope="col">Spanningsklasse</th>
              <th scope="col">kV</th><th scope="col">Materiaal</th><th scope="col"><span className="visually-hidden">Actie</span></th>
            </tr>
          </thead>
          <tbody>
            {features.map((f) => (
              <tr key={f.id}>
                <td>{f.properties.operator}</td>
                <td>{f.properties.sourceRecordId}</td>
                <td>{voltageClassLabels[f.properties.voltageClass] ?? f.properties.voltageClass}</td>
                <td>{f.properties.voltageKv === null ? <em>onbekend</em> : formatCount(f.properties.voltageKv)}</td>
                <td>{f.properties.material ?? <em>onbekend</em>}</td>
                <td>
                  <button type="button" className="secondary small" onClick={() => onShow(f.id)}
                    aria-label={`Toon op kaart: ${f.properties.operator} ${f.properties.sourceRecordId}`}>
                    Toon op kaart
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </details>
  );
}

function Sources({ snapshots, catalog }: { snapshots: SnapshotInfo[]; catalog: SourceItem[] }) {
  const { api } = useSession();
  return (
    <section aria-labelledby="sources-title">
      <h2 id="sources-title">Bronnen en versies</h2>
      {snapshots.length === 0
        ? <p>Geen gepubliceerde import binnen deze filters.</p>
        : (
          <ul className="card-grid">
            {snapshots.map((s) => {
              const source = catalog.find((c) => c.sourceProfile === s.sourceProfile);
              const name = isAreaProfile(s.sourceProfile) ? `${s.operator} (gebied)` : s.operator;
              return (
                <li key={s.snapshotId}>
                  <article className="card" aria-label={`Bron ${name}`}>
                    <h3>{name}</h3>
                    <p className={s.current ? 'badge badge-ok' : 'badge badge-warn'}>
                      {s.current ? 'Huidige publicatie' : 'Historische poging'}
                    </p>
                    <dl className="facts">
                      <dt>Dataset</dt><dd>{s.sourceDataset}</dd>
                      <dt>Spanningsklasse</dt><dd>{voltageClassLabels[s.voltageClass] ?? s.voltageClass}</dd>
                      <dt>Selectie</dt><dd>{formatSelection(s.selection, s.sourceProfile)}</dd>
                      <dt>Mappingversie</dt><dd>{s.mappingVersion}</dd>
                      <dt>Opgehaald</dt><dd>{formatDateTime(s.retrievedAt)}</dd>
                      <dt>Brondatum</dt><dd>{s.sourceDate ? formatDateTime(s.sourceDate) : 'onbekend (niet door de bron geleverd)'}</dd>
                      <dt>Gepubliceerd</dt><dd>{formatDateTime(s.publishedAt)}</dd>
                      <dt>Importjob</dt><dd><Link to={`/jobs/${s.jobId}`}>{s.jobId}</Link></dd>
                    </dl>
                    {source && (
                      <p className="muted small">
                        Bron: <a href={source.attribution.url} target="_blank" rel="noopener noreferrer">{source.attribution.name}</a>
                      </p>
                    )}
                    <ExportButton label="GeoJSON van deze import" unavailableReason={null}
                      load={(signal) => api.exportAssets(s.jobId, { signal })} />
                    <p className="muted small">Bevat de volledige import, niet alleen de lijnen binnen de huidige filters.</p>
                  </article>
                </li>
              );
            })}
          </ul>
        )}
    </section>
  );
}
