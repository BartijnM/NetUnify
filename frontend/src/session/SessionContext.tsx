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
  /** Een gegevensverzoek gaf 401 terwijl de UI nog een sessie had: verlopen of beëindigd. */
  | { kind: 'expired' }
  | { kind: 'error'; error: unknown };

interface SessionContextValue {
  api: NetUnifyApi;
  session: SessionState;
  refresh: () => void;
  /** Meldt aan; gooit ApiError bij onjuiste gegevens of te veel pogingen. */
  login: (userName: string, password: string) => Promise<void>;
  /** Meldt af op de server; ook bij een al verlopen sessie eindigt de UI anoniem. */
  logout: () => Promise<void>;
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
        if (isSessionUser(user)) setSession({ kind: 'authenticated', user });
        else setSession({ kind: 'error', error: new ApiError(200, 'INVALID_RESPONSE') });
      },
      (error: unknown) => {
        if (abort.signal.aborted) return;
        if (error instanceof ApiError && error.status === 401) setSession({ kind: 'anonymous' });
        else setSession({ kind: 'error', error });
      });
    return () => abort.abort();
  }, [api, version]);

  // Een 401 op een gegevensverzoek betekent dat de servercookie niet meer geldt.
  useEffect(() => {
    api.client.onUnauthorized(() => {
      api.client.resetCsrf();
      setSession((current) => (current.kind === 'authenticated' ? { kind: 'expired' } : current));
    });
    return () => api.client.onUnauthorized(null);
  }, [api]);

  const login = useCallback(async (userName: string, password: string) => {
    const user = await api.login(userName, password);
    if (!isSessionUser(user)) throw new ApiError(200, 'INVALID_RESPONSE');
    setSession({ kind: 'authenticated', user });
  }, [api]);

  const logout = useCallback(async () => {
    try {
      await api.logout();
    } catch (error) {
      if (!(error instanceof ApiError && error.status === 401)) throw error;
    }
    setSession({ kind: 'anonymous' });
  }, [api]);

  const value = useMemo(() => ({ api, session, refresh, login, logout }), [api, session, refresh, login, logout]);
  return <SessionContext.Provider value={value}>{children}</SessionContext.Provider>;
}

function isSessionUser(user: unknown): user is SessionUser {
  if (!user || typeof user !== 'object') return false;
  const candidate = user as Partial<SessionUser>;
  return typeof candidate.userName === 'string' && (candidate.role === 'Analyst' || candidate.role === 'Admin');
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
