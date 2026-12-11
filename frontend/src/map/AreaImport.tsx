import { useId, useRef, useState } from 'react';
import { useNavigate } from 'react-router';
import { ApiError } from '../api/client';
import { newIdempotencyKey } from '../api/netunify';
import type { SourceItem } from '../api/types';
import { ErrorMessage } from '../components/Status';
import { formatNumber } from '../format';
import { useSession } from '../session/SessionContext';
import { formatBbox, toImportArea, type Bbox } from './model';

const problems = {
  TOO_LARGE: 'Zoom verder in: dit gebied is te groot om te importeren.',
  OUTSIDE: 'De kaartuitsnede ligt (deels) buiten Nederland.',
  INVALID: 'De kaartuitsnede is geen geldig gebied.',
};

/**
 * Admin importeert de lijnen van één bron binnen de huidige kaartuitsnede (B06). De server zet het
 * WGS84-kader om naar RD, controleert de grenzen en weigert een bron met te veel lijnen.
 * Eén idempotencysleutel per bedoelde aanvraag (bron + gebied); bij een netwerkfout dezelfde sleutel.
 */
export function AreaImport({ sources, extent }: { sources: SourceItem[]; extent: Bbox | null }) {
  const { api } = useSession();
  const navigate = useNavigate();
  const [submitting, setSubmitting] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  const pending = useRef<{ request: string; key: string } | null>(null);
  const titleId = useId();

  const areaSources = sources.filter((s) => s.areaSelection && s.areaLimits);
  if (areaSources.length === 0) return null;
  const limits = areaSources[0]!.areaLimits!;
  const check = extent ? toImportArea(extent, limits.maxAreaKm2) : null;

  const start = async (source: SourceItem) => {
    if (submitting !== null || !check?.ok) return;
    const request = `${source.sourceProfile}|${formatBbox(check.bbox)}`;
    if (pending.current?.request !== request) pending.current = { request, key: newIdempotencyKey() };
    setSubmitting(source.sourceProfile);
    setError(null);
    try {
      const job = await api.createJob(source.sourceProfile, source.mappingVersion, pending.current.key, { bbox: check.bbox });
      pending.current = null;
      navigate(`/jobs/${job.jobId}`);
    } catch (e) {
      // Alleen bij een netwerkfout is opnieuw verzenden dezelfde aanvraag.
      if (!(e instanceof ApiError && e.code === 'NETWORK_ERROR')) pending.current = null;
      setError(e);
    } finally {
      setSubmitting(null);
    }
  };

  return (
    <section className="panel area-import" aria-labelledby={titleId}>
      <h2 id={titleId}>Importeer dit gebied</h2>
      <p>
        Haal de lijnen van één bron op binnen de huidige kaartuitsnede. Maximaal {limits.maxAreaKm2} km² en{' '}
        {limits.maxRecords} lijnen per import; bij meer lijnen mislukt de import zonder iets te publiceren.
        Dit start een echte bronaanroep (Stedin: het lokale bestand).
      </p>
      {check === null && <p className="muted small">De kaart is nog niet geladen.</p>}
      {check && (
        <p className={check.ok ? 'muted small' : 'status status-error'} role={check.ok ? undefined : 'alert'}>
          {check.km2 !== null && <>Huidige uitsnede: ongeveer {formatNumber(check.km2, 1)} km². </>}
          {!check.ok && problems[check.reason]}
        </p>
      )}
      <div className="actions">
        {areaSources.map((source) => (
          <button key={source.sourceProfile} type="button"
            disabled={!check?.ok || !source.available || submitting !== null}
            title={source.available ? undefined : 'Lokale bronbestanden ontbreken'}
            onClick={() => void start(source)}>
            {submitting === source.sourceProfile ? 'Bezig met aanvragen…' : `Importeer ${source.operator}`}
          </button>
        ))}
      </div>
      {areaSources.some((s) => !s.available) && (
        <p className="muted small">
          Niet beschikbaar: {areaSources.filter((s) => !s.available).map((s) => s.operator).join(', ')} (lokale bronbestanden ontbreken).
        </p>
      )}
      {error !== null && <ErrorMessage error={error} />}
      {error instanceof ApiError && error.code === 'NETWORK_ERROR' && (
        <p className="muted small">U kunt veilig opnieuw verzenden: dezelfde aanvraag maakt geen tweede job aan.</p>
      )}
    </section>
  );
}
