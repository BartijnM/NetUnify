import { useId, useRef, useState } from 'react';
import { Link, useNavigate } from 'react-router';
import { ApiError } from '../api/client';
import { newIdempotencyKey } from '../api/netunify';
import type { SourceItem } from '../api/types';
import { ErrorMessage, Loading } from '../components/Status';
import { formatSelection } from '../format';
import { useSession } from '../session/SessionContext';
import { useAsync } from '../useAsync';

/**
 * Admin kiest een toegestaan bronprofiel en ziet vaste selectie en mappingversie vóór starten.
 * Eén idempotencysleutel per bedoelde aanvraag: bij opnieuw verzenden na een netwerkfout wordt
 * dezelfde sleutel gebruikt, zodat de server geen tweede job aanmaakt.
 */
export function StartImport() {
  const { api } = useSession();
  const navigate = useNavigate();
  const catalog = useAsync((signal) => api.sources({ signal }), [api]);
  const [profile, setProfile] = useState<string>('');
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const key = useRef<string | null>(null);
  const busy = useRef(false);
  const legendId = useId();

  const choose = (value: string) => {
    setProfile(value);
    setError(null);
    key.current = newIdempotencyKey();
  };

  const submit = async (source: SourceItem) => {
    if (busy.current) return;
    busy.current = true;
    setSubmitting(true);
    setError(null);
    key.current ??= newIdempotencyKey();
    try {
      const job = await api.createJob(source.sourceProfile, source.mappingVersion, key.current);
      key.current = null;
      navigate(`/jobs/${job.jobId}`);
    } catch (e) {
      // Een afgewezen of conflicterende aanvraag is geen herhaling meer: volgende poging krijgt een nieuwe sleutel.
      if (e instanceof ApiError && (e.code === 'IDEMPOTENCY_CONFLICT' || e.code === 'MAPPING_VERSION_UNSUPPORTED'))
        key.current = null;
      if (e instanceof ApiError && e.code === 'MAPPING_VERSION_UNSUPPORTED') catalog.reload();
      setError(e);
    } finally {
      busy.current = false;
      setSubmitting(false);
    }
  };

  const all = catalog.state.status === 'success' ? catalog.state.data.items : [];
  const items = all.filter((s) => !s.areaSelection);
  const areaItems = all.filter((s) => s.areaSelection);
  const selected = items.find((s) => s.sourceProfile === profile);

  return (
    <section className="panel" aria-labelledby={legendId}>
      <h2 id={legendId}>Import starten</h2>
      {catalog.state.status === 'loading' && <Loading label="Bronnen laden…" />}
      {catalog.state.status === 'error' && <ErrorMessage error={catalog.state.error} onRetry={catalog.reload} />}
      {catalog.state.status === 'success' && (
        <form onSubmit={(e) => { e.preventDefault(); if (selected?.available) void submit(selected); }}>
          <fieldset>
            <legend>Kies een vast bronprofiel</legend>
            {items.map((source) => (
              <label key={source.sourceProfile} className={source.available ? 'choice' : 'choice disabled'}>
                <input type="radio" name="sourceProfile" value={source.sourceProfile}
                  checked={profile === source.sourceProfile} disabled={!source.available || submitting}
                  onChange={() => choose(source.sourceProfile)} />
                <span>
                  <strong>{source.operator}</strong> — {source.sourceProfile}
                  <span className="muted small block">
                    {formatSelection(source.selection)} · mapping {source.mappingVersion}
                    {!source.available && ' · niet beschikbaar: lokale bronbestanden ontbreken'}
                  </span>
                </span>
              </label>
            ))}
          </fieldset>
          {areaItems.length > 0 && (
            <p className="muted small">
              Een eigen gebied importeren ({areaItems.map((s) => s.operator).join(', ')}) start u vanaf
              de <Link to="/kaart">kaart</Link>: zoom in en kies &lsquo;Importeer dit gebied&rsquo;.
              {areaItems[0]?.areaLimits && ` Maximaal ${areaItems[0].areaLimits.maxAreaKm2} km² en ${
                areaItems[0].areaLimits.maxRecords} lijnen per import.`}
            </p>
          )}
          {selected && (
            <p className="notice">
              Dit start een echte bronaanroep voor <strong>{selected.operator}</strong> met de vaste selectie
              ({formatSelection(selected.selection)}). Live brondata kan sinds een eerdere import veranderd zijn.
            </p>
          )}
          <button type="submit" disabled={!selected?.available || submitting}>
            {submitting ? 'Bezig met aanvragen…' : 'Import starten'}
          </button>
          {error !== null && <ErrorMessage error={error} />}
          {error instanceof ApiError && error.code === 'NETWORK_ERROR' && (
            <p className="muted small">U kunt veilig opnieuw verzenden: dezelfde aanvraag maakt geen tweede job aan.</p>
          )}
        </form>
      )}
    </section>
  );
}
