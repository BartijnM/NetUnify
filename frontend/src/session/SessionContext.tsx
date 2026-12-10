import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { ApiError } from '../api/client';
import { NetUnifyApi } from '../api/netunify';
import type { Role, SessionUser } from '../api/types';

/**
 * Sessiestatus uit GET /api/v1/auth/me. De server bepaalt de rol; de UI gebruikt die alleen
 * voor zichtbaarheid. Er bestaat hier geen manier om zelf een rol of identiteit te kiezen.
 */
export type SessionState =
  | { kind: 'loading' }
  | { kind: 'authenticated'; user: SessionUser }
  | { kind: 'anonymous' }
  /** /auth/me ontbreekt nog op de server: lokale aanmelding volgt in I01. */
  | { kind: 'unavailable' }
  | { kind: 'error'; error: unknown };

interface SessionContextValue {
  api: NetUnifyApi;
  session: SessionState;
  refresh: () => void;
}

const SessionContext = createContext<SessionContextValue | null>(null);

export function SessionProvider({ api, children }: { api: NetUnifyApi; children: ReactNode }) {
  const [session, setSession] = useState<SessionState>({ kind: 'loading' });
  const [version, setVersion] = useState(0);
  const refresh = useCallback(() => setVersion((v) => v + 1), []);

  useEffect(() => {
    const abort = new AbortController();
    api.me({ signal: abort.signal }).then(
      (user) => {
        if (user && typeof user.userName === 'string' && (user.role === 'Analyst' || user.role === 'Admin'))
          setSession({ kind: 'authenticated', user });
        else setSession({ kind: 'error', error: new ApiError(200, 'INVALID_RESPONSE') });
      },
      (error: unknown) => {
        if (abort.signal.aborted) return;
        if (error instanceof ApiError && error.status === 401) setSession({ kind: 'anonymous' });
        else if (error instanceof ApiError && error.status === 404) setSession({ kind: 'unavailable' });
        else setSession({ kind: 'error', error });
      });
    return () => abort.abort();
  }, [api, version]);

  const value = useMemo(() => ({ api, session, refresh }), [api, session, refresh]);
  return <SessionContext.Provider value={value}>{children}</SessionContext.Provider>;
}

export function useSession(): SessionContextValue {
  const value = useContext(SessionContext);
  if (!value) throw new Error('useSession vereist SessionProvider.');
  return value;
}

/** Alleen voor zichtbaarheid van knoppen; de server dwingt rechten altijd opnieuw af. */
export function hasRole(session: SessionState, role: Role): boolean {
  if (session.kind !== 'authenticated') return false;
  return role === 'Analyst' ? true : session.user.role === 'Admin';
}
