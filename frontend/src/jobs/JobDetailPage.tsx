import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router';
import { ApiError } from '../api/client';
import { newIdempotencyKey } from '../api/netunify';
import type { JobDetailDto } from '../api/types';
import { Empty, ErrorMessage, Loading } from '../components/Status';
import { formatCount, formatDateTime, formatSelection } from '../format';
import { hasRole, useSession } from '../session/SessionContext';
import { usePaged } from '../usePaged';
import { JobExports } from './Exports';
import { StatusBadge } from './JobsPage';
import { describeEvent, describeJobError, describeReason, isActive, statusLabels } from './labels';
import { timing } from './timing';

type Load = { status: 'loading' } | { status: 'ready'; job: JobDetailDto; pollError: unknown } | { status: 'error'; error: unknown };

/** Pollt de opgeslagen status tot een eindstatus; de databasebeslissing is leidend. */
function useJob(jobId: string) {
  const { api } = useSession();
  const [state, setState] = useState<Load>({ status: 'loading' });
  const [version, setVersion] = useState(0);
  const reload = useCallback(() => setVersion((v) => v + 1), []);

  useEffect(() => {
    const abort = new AbortController();
    let timer: ReturnType<typeof setTimeout> | undefined;
    const tick = async () => {
      try {
        const job = await api.job(jobId, { signal: abort.signal });
        if (abort.signal.aborted) return;
        setState({ status: 'ready', job, pollError: null });
        if (isActive(job.status)) timer = setTimeout(() => void tick(), timing.detailPollMs);
      } catch (error) {
        if (abort.signal.aborted) return;
        // Na een eerdere geslaagde lezing blijft de laatst bekende status zichtbaar.
        setState((s) => s.status === 'ready' ? { ...s, pollError: error } : { status: 'error', error });
      }
    };
    void tick();
    return () => { abort.abort(); clearTimeout(timer); };
  }, [api, jobId, version]);

  return { state, reload };
}

export function JobDetailPage() {
  const { jobId = '' } = useParams();
  // Een andere job (bijvoorbeeld na retry) begint met een schone toestand.
  return <JobDetail key={jobId} jobId={jobId} />;
}

function JobDetail({ jobId }: { jobId: string }) {
  const { state, reload } = useJob(jobId);

  if (state.status === 'loading') return <Loading label="Job laden…" />;
  if (state.status === 'error') {
    if (state.error instanceof ApiError && state.error.status === 404)
      return (
        <section aria-labelledby="job-title">
          <h1 id="job-title">Job niet gevonden</h1>
          <p><Link to="/jobs">Terug naar jobs</Link></p>
        </section>
      );
    return <ErrorMessage error={state.error} onRetry={reload} />;
  }
  const { job, pollError } = state;
  return (
    <section aria-labelledby="job-title">
      <p><Link to="/jobs">← Alle jobs</Link></p>
      <h1 id="job-title">Import {job.operator}</h1>
      <p aria-live="polite">Status: <StatusBadge status={job.status} />
        {isActive(job.status) && <span className="muted small"> — wordt automatisch bijgewerkt</span>}
      </p>
      {pollError !== null && <ErrorMessage error={pollError} onRetry={reload} />}
      <JobFacts job={job} />
      <JobActions job={job} onChanged={reload} />
      <JobExports job={job} />
      <h2>Quarantaine</h2>
      <QuarantineList job={job} />
      <h2>Auditlog</h2>
      <AuditList jobId={job.jobId} version={`${job.status}-${job.cancelRequested}-${job.finishedAt ?? ''}`} />
    </section>
  );
}

function JobFacts({ job }: { job: JobDetailDto }) {
  const error = describeJobError(job.errorCode);
  return (
    <>
      {job.cancelRequested && job.status === 'running' && (
        <p className="notice">Annuleringsverzoek geregistreerd. De status blijft "{statusLabels.running}" tot de verwerking werkelijk is gestopt.</p>
      )}
      {error && <p className="status status-error" role="note">{error}</p>}
      {job.status === 'running' && <p className="muted">Bezig is nog geen publicatie: de vorige geslaagde versie blijft gelden tot deze import slaagt.</p>}
      <dl className="facts">
        <dt>Job-ID</dt><dd><code>{job.jobId}</code></dd>
        {job.retryOf && <><dt>Herhaling van</dt><dd><Link to={`/jobs/${job.retryOf}`}>vorige poging</Link></dd></>}
        <dt>Bronprofiel</dt><dd>{job.sourceProfile} · mapping {job.mappingVersion}</dd>
        <dt>Dataset</dt><dd>{job.dataset}</dd>
        <dt>Selectie</dt><dd>{formatSelection(job.selection, job.sourceProfile)}</dd>
        <dt>Aangevraagd</dt><dd>{formatDateTime(job.submittedAt)}</dd>
        <dt>Gestart</dt><dd>{job.startedAt ? formatDateTime(job.startedAt) : 'nog niet gestart'}</dd>
        <dt>Afgerond</dt><dd>{job.finishedAt ? formatDateTime(job.finishedAt) : '—'}</dd>
        <dt>Tellingen</dt>
        <dd>
          {job.counts
            ? <>gelezen {formatCount(job.counts.read)}, geaccepteerd {formatCount(job.counts.accepted)}, quarantaine {formatCount(job.counts.quarantined)}
              {!job.countsAreFinal && <strong> (voorlopig)</strong>}</>
            : 'nog geen tellingen'}
        </dd>
        <dt>Resultaat</dt><dd>{job.resultAvailable ? 'Opgeslagen en gepubliceerd' : 'Geen beschikbaar resultaat'}</dd>
        {job.resultAvailable && (
          <><dt>Kaart</dt><dd><Link to={`/kaart?jobId=${encodeURIComponent(job.jobId)}`}>Bekijk deze poging op de kaart</Link></dd></>
        )}
      </dl>
    </>
  );
}

function JobActions({ job, onChanged }: { job: JobDetailDto; onChanged: () => void }) {
  const { api, session } = useSession();
  const navigate = useNavigate();
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const retryKey = useRef<{ jobId: string; key: string } | null>(null);
  const inFlight = useRef(false);

  if (!hasRole(session, 'Admin')) return null;
  const canCancel = isActive(job.status) && !job.cancelRequested;
  const canRetry = job.status === 'failed' || job.status === 'cancelled';
  if (!canCancel && !canRetry) return null;

  const run = async (action: () => Promise<void>) => {
    if (inFlight.current) return;
    inFlight.current = true;
    setBusy(true);
    setError(null);
    try { await action(); } catch (e) {
      setError(e);
      if (e instanceof ApiError && e.status === 409) onChanged();
    } finally {
      inFlight.current = false;
      setBusy(false);
    }
  };

  const cancel = () => run(async () => {
    await api.cancelJob(job.jobId);
    setConfirming(false);
    onChanged();
  });

  const retry = () => run(async () => {
    if (retryKey.current?.jobId !== job.jobId) retryKey.current = { jobId: job.jobId, key: newIdempotencyKey() };
    const next = await api.retryJob(job.jobId, retryKey.current.key);
    retryKey.current = null;
    navigate(`/jobs/${next.jobId}`);
  });

  return (
    <div className="actions" role="group" aria-label="Jobacties">
      {canCancel && !confirming && <button type="button" onClick={() => setConfirming(true)} disabled={busy}>Import annuleren</button>}
      {canCancel && confirming && (
        <>
          <span>Annulering aanvragen? Een lopende bronaanroep stopt pas bij het volgende controlepunt.</span>
          <button type="button" className="danger" onClick={() => void cancel()} disabled={busy}>
            {busy ? 'Bezig…' : 'Bevestig annuleren'}
          </button>
          <button type="button" className="secondary" onClick={() => setConfirming(false)} disabled={busy}>Terug</button>
        </>
      )}
      {canRetry && (
        <button type="button" onClick={() => void retry()} disabled={busy}>
          {busy ? 'Bezig met aanvragen…' : 'Opnieuw proberen (nieuwe poging)'}
        </button>
      )}
      {error !== null && <ErrorMessage error={error} />}
    </div>
  );
}

function QuarantineList({ job }: { job: JobDetailDto }) {
  const { api } = useSession();
  const final = !isActive(job.status);
  const { state, refresh, loadMore } = usePaged(
    (cursor, signal) => final ? api.jobErrors(job.jobId, cursor, { signal }) : Promise.resolve({ items: [], nextCursor: null }),
    [api, job.jobId, final]);
  if (!final) return <Empty>Quarantaine is beschikbaar nadat de job is afgerond.</Empty>;
  if (state.status === 'loading') return <Loading label="Quarantaine laden…" />;
  if (state.status === 'error') return <ErrorMessage error={state.error} onRetry={() => refresh()} />;
  if (state.items.length === 0)
    return <Empty>{job.status === 'succeeded'
      ? 'Geen records in quarantaine.'
      : 'Geen definitieve quarantaine: deze poging is niet geslaagd. Dat betekent niet dat de bron foutloos was.'}</Empty>;
  return (
    <>
      <div className="table-wrap">
        <table className="data-table">
          <caption className="visually-hidden">Records in quarantaine</caption>
          <thead><tr><th scope="col">Record</th><th scope="col">Bron-ID</th><th scope="col">Reden</th></tr></thead>
          <tbody>
            {state.items.map((e) => (
              <tr key={`${e.recordNumber}-${e.sourceRecordId ?? ''}-${e.reasonCode}`}>
                <td>{e.recordNumber}</td><td>{e.sourceRecordId ?? <span className="muted">onbekend</span>}</td>
                <td>{describeReason(e.reasonCode)} <span className="muted small">({e.reasonCode})</span></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {state.error !== null && <ErrorMessage error={state.error} onRetry={() => refresh()} />}
      {state.nextCursor && <button type="button" className="secondary" onClick={loadMore} disabled={state.loadingMore}>Meer laden</button>}
    </>
  );
}

function AuditList({ jobId, version }: { jobId: string; version: string }) {
  const { api } = useSession();
  const { state, refresh, loadMore } = usePaged((cursor, signal) => api.jobAudit(jobId, cursor, { signal }), [api, jobId, version]);
  if (state.status === 'loading' && state.items.length === 0) return <Loading label="Audit laden…" />;
  if (state.status === 'error') return <ErrorMessage error={state.error} onRetry={() => refresh()} />;
  if (state.items.length === 0) return <Empty>Geen auditgebeurtenissen.</Empty>;
  return (
    <>
      <ol className="audit">
        {state.items.map((a) => (
          <li key={a.eventId}>
            <time dateTime={a.at}>{formatDateTime(a.at)}</time> — {describeEvent(a.eventType)}
            <span className="muted small"> door {a.actorId}{a.errorCode ? ` · ${a.errorCode}` : ''}</span>
          </li>
        ))}
      </ol>
      {state.error !== null && <ErrorMessage error={state.error} onRetry={() => refresh()} />}
      {state.nextCursor && <button type="button" className="secondary" onClick={loadMore} disabled={state.loadingMore}>Meer laden</button>}
    </>
  );
}
