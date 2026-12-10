import { useEffect, useId } from 'react';
import { Link, useSearchParams } from 'react-router';
import { ApiError } from '../api/client';
import type { JobDto, JobStatus } from '../api/types';
import { Empty, ErrorMessage, Loading } from '../components/Status';
import { formatCount, formatDateTime } from '../format';
import { hasRole, useSession } from '../session/SessionContext';
import { usePaged } from '../usePaged';
import { isActive, statusLabels } from './labels';
import { StartImport } from './StartImport';
import { timing } from './timing';

const operators = ['Liander', 'Enexis', 'Stedin'] as const;
const statuses = Object.keys(statusLabels) as JobStatus[];

export function JobsPage() {
  const { api, session } = useSession();
  const [params, setParams] = useSearchParams();
  const operatorParam = params.get('operator');
  const statusParam = params.get('status');
  // Alleen bekende waarden doorgeven; een handmatig gewijzigde URL geeft geen 400.
  const operator = operators.find((o) => o === operatorParam);
  const status = statuses.find((s) => s === statusParam);
  const { state, refresh, loadMore } = usePaged(
    (cursor, signal) => api.jobs({ limit: 20, ...(cursor ? { cursor } : {}), ...(operator ? { operator } : {}),
      ...(status ? { status } : {}) }, { signal }),
    [api, operator, status]);

  // Ververs de eerste pagina zolang er zichtbare actieve jobs zijn en niet verder is gebladerd.
  const hasActive = state.items.some((job) => isActive(job.status));
  useEffect(() => {
    if (state.status !== 'ready' || state.pages !== 1 || !hasActive) return;
    const timer = setTimeout(() => refresh(true), timing.listPollMs);
    return () => clearTimeout(timer);
  }, [state, hasActive, refresh]);

  const setFilter = (key: 'operator' | 'status', value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value); else next.delete(key);
    setParams(next, { replace: true });
  };

  const operatorId = useId();
  const statusId = useId();
  const cursorExpired = state.error instanceof ApiError && state.error.code === 'INVALID_CURSOR';

  return (
    <section aria-labelledby="jobs-title">
      <h1 id="jobs-title">Jobs</h1>
      <p className="lead">Echte opgeslagen importpogingen, nieuwste eerst. Een retry is een nieuwe poging met een verwijzing naar de vorige.</p>

      {hasRole(session, 'Admin') && <StartImport />}

      <form className="filters" aria-label="Jobs filteren" onSubmit={(e) => e.preventDefault()}>
        <label htmlFor={operatorId}>Bron</label>
        <select id={operatorId} value={operator ?? ''} onChange={(e) => setFilter('operator', e.target.value)}>
          <option value="">Alle bronnen</option>
          {operators.map((o) => <option key={o} value={o}>{o}</option>)}
        </select>
        <label htmlFor={statusId}>Status</label>
        <select id={statusId} value={status ?? ''} onChange={(e) => setFilter('status', e.target.value)}>
          <option value="">Alle statussen</option>
          {statuses.map((s) => <option key={s} value={s}>{statusLabels[s]}</option>)}
        </select>
        <button type="button" onClick={() => refresh()}>Vernieuwen</button>
      </form>

      {state.status === 'loading' && <Loading label="Jobs laden…" />}
      {state.status === 'error' && <ErrorMessage error={state.error} onRetry={() => refresh()} />}
      {state.status === 'ready' && (state.items.length === 0
        ? <Empty>{operator || status ? 'Geen jobs voor deze filters.' : 'Er zijn nog geen importjobs.'}</Empty>
        : (
          <>
            <JobTable jobs={state.items} />
            {state.error !== null && (cursorExpired
              ? <ErrorMessage error={state.error} onRetry={() => refresh()} />
              : <ErrorMessage error={state.error} onRetry={loadMore} />)}
            {state.nextCursor && !cursorExpired && (
              <button type="button" className="secondary" onClick={loadMore} disabled={state.loadingMore}>
                {state.loadingMore ? 'Laden…' : 'Meer jobs laden'}
              </button>
            )}
          </>
        ))}
    </section>
  );
}

function JobTable({ jobs }: { jobs: JobDto[] }) {
  return (
    <div className="table-wrap">
      <table className="data-table">
        <caption className="visually-hidden">Importjobs</caption>
        <thead>
          <tr>
            <th scope="col">Aangevraagd</th>
            <th scope="col">Bron</th>
            <th scope="col">Status</th>
            <th scope="col">Gelezen / geaccepteerd / quarantaine</th>
          </tr>
        </thead>
        <tbody>
          {jobs.map((job) => (
            <tr key={job.jobId}>
              <td><Link to={`/jobs/${job.jobId}`}>{formatDateTime(job.submittedAt)}</Link></td>
              <td>{job.operator}<span className="muted small block">{job.dataset}</span></td>
              <td><StatusBadge status={job.status} /></td>
              <td>{job.counts
                ? `${formatCount(job.counts.read)} / ${formatCount(job.counts.accepted)} / ${formatCount(job.counts.quarantined)}`
                : <span className="muted">nog geen tellingen</span>}
                {job.counts && isActive(job.status) && <span className="muted small"> (voorlopig)</span>}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export function StatusBadge({ status }: { status: JobStatus }) {
  return <span className={`badge status-${status}`}>{statusLabels[status]}</span>;
}
