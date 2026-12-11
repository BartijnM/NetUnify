import type { ImportQuality, SnapshotInfo, SourceItem } from '../api/types';
import { Empty, ErrorMessage, Loading } from '../components/Status';
import { formatCount, formatDateTime, formatPercent, formatSelection } from '../format';
import { useSession } from '../session/SessionContext';
import { useAsync } from '../useAsync';

const unavailableReasons: Record<string, string> = {
  SOURCE_FILES_MISSING: 'De vijf lokale Stedin-bestanden ontbreken (map stedin in de datamap, zie de handleiding).',
};

export function OverviewPage() {
  const { api } = useSession();
  const { state, reload } = useAsync(async (signal) => {
    const [catalog, insights] = await Promise.all([api.sources({ signal }), api.insights({}, { signal })]);
    return { catalog, insights };
  }, [api]);

  return (
    <section aria-labelledby="overview-title">
      <h1 id="overview-title">Overzicht</h1>
      <p className="lead">
        Per bronprofiel: importselectie, beschikbaarheid en de huidige gepubliceerde versie met de kwaliteit van die volledige import.
        Een gebiedsprofiel importeert het gebied dat de Admin op de kaart kiest.
      </p>
      {state.status === 'loading' && <Loading />}
      {state.status === 'error' && <ErrorMessage error={state.error} onRetry={reload} />}
      {state.status === 'success' && (state.data.catalog.items.length === 0
        ? <Empty>Er zijn geen bronprofielen geconfigureerd.</Empty>
        : (
          <>
            <p className="notice">
              De selecties verschillen in gebied en spanningsniveau (LS tegenover MS). Ze zijn niet onderling vergelijkbaar als volledige netten.
            </p>
            <ul className="card-grid">
              {state.data.catalog.items.map((source) => {
                const snapshot = state.data.insights.snapshots.find(
                  (s) => s.sourceProfile === source.sourceProfile && s.current);
                const quality = snapshot && state.data.insights.importQuality.find(
                  (q) => q.snapshotId === snapshot.snapshotId);
                return (
                  <li key={source.sourceProfile}>
                    <SourceCard source={source} snapshot={snapshot} quality={quality} />
                  </li>
                );
              })}
            </ul>
          </>
        ))}
    </section>
  );
}

function SourceCard({ source, snapshot, quality }: {
  source: SourceItem; snapshot: SnapshotInfo | undefined; quality: ImportQuality | undefined;
}) {
  const titleId = `source-${source.sourceProfile}`;
  return (
    <article className="card" aria-labelledby={titleId}>
      <h2 id={titleId}>{source.areaSelection ? `${source.operator} (gebied)` : source.operator}</h2>
      <p className="muted">{source.sourceProfile} · mapping {source.mappingVersion}</p>
      <p className={source.available ? 'badge badge-ok' : 'badge badge-warn'}>
        {source.available ? 'Beschikbaar' : 'Niet beschikbaar'}
      </p>
      {!source.available && (
        <p>{unavailableReasons[source.unavailableReason ?? ''] ?? 'De bron is lokaal niet beschikbaar.'}</p>
      )}
      <dl className="facts">
        <dt>Dataset</dt><dd>{source.dataset}</dd>
        <dt>Selectie</dt><dd>{formatSelection(snapshot?.selection ?? source.selection, source.sourceProfile)}</dd>
        <dt>Huidige publicatie</dt>
        <dd>{snapshot ? formatDateTime(snapshot.publishedAt) : 'Nog geen geslaagde import gepubliceerd'}</dd>
        {snapshot && quality && (
          <>
            <dt>Gelezen / geaccepteerd / quarantaine</dt>
            <dd>
              {formatCount(quality.read)} / {formatCount(quality.accepted)} / {formatCount(quality.quarantined)}
              {' '}({formatPercent(quality.acceptedPercent)} geaccepteerd)
            </dd>
            <dt>Bekende exacte spanning</dt><dd>{formatPercent(quality.knownVoltageKvPercent)}</dd>
            <dt>Bekend materiaal</dt><dd>{formatPercent(quality.knownMaterialPercent)}</dd>
          </>
        )}
      </dl>
      <p className="muted small">
        Bron: <a href={source.attribution.url} target="_blank" rel="noopener noreferrer">{source.attribution.name}</a>
      </p>
    </article>
  );
}
