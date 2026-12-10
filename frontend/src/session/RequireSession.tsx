import { useEffect, useId, useRef, useState, type FormEvent } from 'react';
import { Outlet } from 'react-router';
import { ApiError } from '../api/client';
import { describeError } from '../api/messages';
import { Loading } from '../components/Status';
import { useSession } from './SessionContext';

/**
 * Schermen met brongegevens vragen een sessie. Zonder sessie verschijnt het aanmeldformulier op
 * dezelfde plek; na aanmelden toont dezelfde route de pagina. Dit is alleen gebruiksgemak: de
 * server weigert gegevens zonder geldige cookie en rol hoe dan ook.
 */
export function RequireSession() {
  const { session } = useSession();
  switch (session.kind) {
    case 'loading': return <Loading label="Sessie controleren…" />;
    case 'anonymous': return <LoginPanel expired={false} />;
    case 'expired': return <LoginPanel expired />;
    // Bij 'error' tonen pagina's hun eigen foutmelding (bijv. server onbereikbaar).
    default: return <Outlet />;
  }
}

type FormState = { kind: 'idle' } | { kind: 'busy' } | { kind: 'failed'; error: unknown };

function LoginPanel({ expired }: { expired: boolean }) {
  const { login } = useSession();
  const [userName, setUserName] = useState('');
  const [password, setPassword] = useState('');
  const [state, setState] = useState<FormState>({ kind: 'idle' });
  const errorRef = useRef<HTMLDivElement>(null);
  const mounted = useRef(true);
  const ids = { user: useId(), password: useId(), error: useId() };

  // In StrictMode draait dit effect twee keer (mount, cleanup, mount): daarom ook expliciet op true zetten.
  useEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; };
  }, []);
  useEffect(() => {
    if (state.kind === 'failed') errorRef.current?.focus();
  }, [state]);

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (state.kind === 'busy') return;
    setState({ kind: 'busy' });
    try {
      await login(userName, password);
      // Bij succes vervangt de pagina dit formulier; het wachtwoord verdwijnt met de component.
    } catch (error) {
      if (!mounted.current) return;
      setPassword('');
      setState({ kind: 'failed', error });
    }
  }

  const failed = state.kind === 'failed' ? state.error : null;
  return (
    <section className="login" aria-labelledby={`${ids.user}-title`}>
      <h1 id={`${ids.user}-title`}>Aanmelden</h1>
      {expired
        ? <p className="status status-empty" role="status">Uw sessie is verlopen of beëindigd. Meld u opnieuw aan.</p>
        : <p>Meld u aan met een lokaal NetUnify-account om bronnen, jobs en de kaart te bekijken.</p>}
      {failed !== null && (
        <div className="status status-error" role="alert" id={ids.error} tabIndex={-1} ref={errorRef}>
          <p>{describeError(failed)}</p>
          {failed instanceof ApiError && failed.traceId && failed.code !== 'INVALID_CREDENTIALS' && (
            <p className="trace">Trace-ID: <code>{failed.traceId}</code></p>
          )}
        </div>
      )}
      <form onSubmit={submit}>
        <label htmlFor={ids.user}>Gebruikersnaam</label>
        <input id={ids.user} name="username" autoComplete="username" required maxLength={64}
          autoCapitalize="none" spellCheck={false} value={userName}
          aria-describedby={failed !== null ? ids.error : undefined}
          onChange={(e) => setUserName(e.target.value)} />
        <label htmlFor={ids.password}>Wachtwoord</label>
        <input id={ids.password} name="password" type="password" autoComplete="current-password" required
          maxLength={128} value={password}
          onChange={(e) => setPassword(e.target.value)} />
        <button type="submit" disabled={state.kind === 'busy'}>
          {state.kind === 'busy' ? 'Bezig met aanmelden…' : 'Aanmelden'}
        </button>
      </form>
      <p className="muted small">
        Accounts worden lokaal aangemaakt door een beheerder (zie backend/README). Er bestaat geen standaardaccount.
      </p>
    </section>
  );
}
