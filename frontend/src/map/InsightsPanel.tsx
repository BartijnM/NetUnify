import { Link } from 'react-router';
import type { CountItem, DensityValue, ImportQuality, InsightNote, Insights, SnapshotInfo } from '../api/types';
import { formatCount, formatLength, formatNumber, formatPercent, isAreaProfile } from '../format';
import { describeReason } from '../jobs/labels';
import { areaKinds, describeField, describeFieldNote, describeNote, describeNullReason } from './labels';
import { voltageClassLabels } from './model';

/** Kwaliteitsmaten, mix en gebiedsgebonden dichtheid. null blijft null, met de reden erbij. */
export function InsightsPanel({ insights }: { insights: Insights }) {
  const { selection, density } = insights;
  return (
    <section aria-labelledby="insights-title" className="insights">
      <h2 id="insights-title">Inzichten</h2>
      {insights.notes.length > 0 && (
        <ul className="notice-list" aria-label="Toelichting bij deze inzichten">
          {insights.notes.map((code) => <li key={code}>{describeNote(code)}</li>)}
        </ul>
      )}

      <h3>Selectie</h3>
      <p>
        <strong>{formatCount(selection.assetCount)}</strong> geaccepteerde assets, samen{' '}
        <strong>{formatLength(selection.fullGeometryLengthMeters)}</strong> lijnlengte.
        {' '}<span className="muted">Volledige lijnen, ook het deel buiten het gekozen gebied.</span>
      </p>
      <Notes notes={selection.notes} />
      <div className="mix-grid">
        <Mix title="Netbeheerder" items={selection.operators} />
        <Mix title="Spanningsklasse" items={selection.voltageClasses}
          label={(v) => (v === null ? 'onbekend' : voltageClassLabels[v] ?? v)} />
        <Mix title="Exacte spanning (kV)"
          items={selection.voltageKv.map((i) => ({ value: i.voltageKv === null ? null : formatNumber(i.voltageKv, 3), count: i.count, percent: i.percent }))} />
        <Mix title="Materiaal" items={selection.materials} />
      </div>

      <h3>Dichtheid binnen het analysegebied</h3>
      <p className="muted">
        Alleen het deel van iedere lijn binnen het analysegebied telt mee. Het analysegebied is de vaste importselectie van
        de bron, of het deel daarvan binnen het gekozen gebied.
      </p>
      <p>
        Gezamenlijk: <strong>{densityText(density.combined)}</strong>
      </p>
      {density.bySource.length > 0 && <DensityTable values={density.bySource} snapshots={insights.snapshots} />}

      <h3>Importkwaliteit</h3>
      <p className="muted">Per gekozen import; geldt voor de volledige import, niet voor het gekozen gebied.</p>
      {insights.importQuality.length === 0
        ? <p>Geen gepubliceerde import gekozen, dus geen kwaliteitsmaten.</p>
        : (
          <ul className="card-grid">
            {insights.importQuality.map((quality) => (
              <li key={quality.snapshotId}><QualityCard quality={quality} /></li>
            ))}
          </ul>
        )}
    </section>
  );
}

function Notes({ notes }: { notes: InsightNote[] }) {
  if (notes.length === 0) return null;
  return (
    <ul className="muted small">
      {notes.map((n) => <li key={`${n.field}-${n.code}`}>{describeField(n.field)}: {describeFieldNote(n.code)}</li>)}
    </ul>
  );
}

function Mix({ title, items, label = (v) => v ?? 'onbekend' }: {
  title: string; items: CountItem[]; label?: (value: string | null) => string;
}) {
  return (
    <div className="table-wrap">
      <table className="data-table compact">
        <caption>{title}</caption>
        <thead><tr><th scope="col">Waarde</th><th scope="col">Aantal</th><th scope="col">Aandeel</th></tr></thead>
        <tbody>
          {items.length === 0
            ? <tr><td colSpan={3}>Geen assets</td></tr>
            : items.map((item) => (
              <tr key={item.value ?? '∅'}>
                <td>{item.value === null ? <em>{label(null)}</em> : label(item.value)}</td>
                <td>{formatCount(item.count)}</td>
                <td>{formatPercent(item.percent)}</td>
              </tr>
            ))}
        </tbody>
      </table>
    </div>
  );
}

function densityText(value: DensityValue): string {
  if (value.metersPerKm2 === null) return describeNullReason(value.nullReason);
  return `${formatNumber(value.metersPerKm2, 0)} m/km²`;
}

function DensityTable({ values, snapshots }: { values: DensityValue[]; snapshots: SnapshotInfo[] }) {
  return (
    <div className="table-wrap">
      <table className="data-table">
        <caption>Dichtheid per bron</caption>
        <thead>
          <tr>
            <th scope="col">Bron</th><th scope="col">Dichtheid</th><th scope="col">Lengte binnen gebied</th>
            <th scope="col">Oppervlak</th><th scope="col">Analysegebied (EPSG:28992)</th>
          </tr>
        </thead>
        <tbody>
          {values.map((value, index) => {
            const snapshot = snapshots.find((s) => s.snapshotId === value.snapshotId);
            return (
              <tr key={value.snapshotId ?? index}>
                <th scope="row">{snapshot ? (isAreaProfile(snapshot.sourceProfile) ? `${snapshot.operator} (gebied)` : snapshot.operator) : value.sourceProfile ?? 'onbekend'}</th>
                <td>{densityText(value)}</td>
                <td>{formatLength(value.clippedLengthMeters, 'n.v.t.')}</td>
                <td>{value.areaKm2 === null ? 'n.v.t.' : `${formatNumber(value.areaKm2, 4)} km²`}</td>
                <td>
                  {value.area === null ? 'geen' : (
                    <>
                      {areaKinds[value.area.kind] ?? value.area.kind}
                      <br /><span className="muted small">bron [{value.area.sourceBbox.join(', ')}]</span>
                    </>
                  )}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

function QualityCard({ quality: q }: { quality: ImportQuality }) {
  const titleId = `quality-${q.snapshotId}`;
  const percentOrReason = (value: number | null, field: string) =>
    value === null ? describeNullReason(q.notes.find((n) => n.field === field)?.code ?? null) : formatPercent(value);
  return (
    <article className="card" aria-labelledby={titleId}>
      <h4 id={titleId}>{isAreaProfile(q.sourceProfile) ? `${q.operator} (gebied)` : q.operator}</h4>
      <p className="muted small">{q.sourceProfile} · <Link to={`/jobs/${q.jobId}`}>importjob</Link></p>
      <dl className="facts">
        <dt>Gelezen / geaccepteerd / quarantaine</dt>
        <dd>{formatCount(q.read)} / {formatCount(q.accepted)} / {formatCount(q.quarantined)}</dd>
        <dt>Geaccepteerd</dt><dd>{percentOrReason(q.acceptedPercent, 'acceptedPercent')}</dd>
        <dt>In quarantaine</dt><dd>{percentOrReason(q.quarantinedPercent, 'quarantinedPercent')}</dd>
        <dt>Records met bron-ID</dt><dd>{percentOrReason(q.sourceIdsPresentPercent, 'sourceIdsPresentPercent')}</dd>
        <dt>Extra duplicaatvoorkomens</dt><dd>{formatCount(q.extraDuplicateOccurrences, 'niet gemeten')}</dd>
        <dt>Afgekeurd wegens duplicaat</dt><dd>{formatCount(q.duplicateRejectedRecords, 'niet gemeten')}</dd>
        <dt>Bruikbare geometrie</dt><dd>{percentOrReason(q.geometriesUsablePercent, 'geometriesUsablePercent')}</dd>
        <dt>Bekende exacte spanning</dt><dd>{percentOrReason(q.knownVoltageKvPercent, 'knownVoltageKvPercent')}</dd>
        <dt>Bekend materiaal</dt><dd>{percentOrReason(q.knownMaterialPercent, 'knownMaterialPercent')}</dd>
      </dl>
      {q.quarantineReasons.length > 0 && (
        <>
          <p className="small"><strong>Quarantaineredenen</strong></p>
          <ul className="small">
            {q.quarantineReasons.map((r) => <li key={r.reasonCode}>{describeReason(r.reasonCode)}: {formatCount(r.count)}</li>)}
          </ul>
        </>
      )}
    </article>
  );
}
