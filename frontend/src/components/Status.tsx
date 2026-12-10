import type { ReactNode } from 'react';
import { ApiError } from '../api/client';
import { describeError, isUnauthenticated } from '../api/messages';
import { useSession } from '../session/SessionContext';

export function Loading({ label = 'Gegevens laden…' }: { label?: string }) {
  return <p className="status status-loading" role="status">{label}</p>;
}

export function Empty({ children }: { children: ReactNode }) {
  return <p className="status status-empty">{children}</p>;
}

/** Veilige foutweergave met traceId voor ondersteuning; geen ruwe foutdetails. */
export function ErrorMessage({ error, onRetry }: { error: unknown; onRetry?: () => void }) {
  const { session } = useSession();
  const traceId = error instanceof ApiError ? error.traceId : null;
  return (
    <div className="status status-error" role="alert">
      <p>{describeError(error)}</p>
      {isUnauthenticated(error) && session.kind === 'unavailable' && (
        <p>Lokale aanmelding wordt nog gebouwd (I01). Tot die tijd geeft de beveiligde API terecht 401.</p>
      )}
      {traceId && <p className="trace">Trace-ID: <code>{traceId}</code></p>}
      {onRetry && <button type="button" onClick={onRetry}>Opnieuw proberen</button>}
    </div>
  );
}
