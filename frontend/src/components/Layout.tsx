import { useEffect, useId, useRef, useState } from 'react';
import { NavLink, Outlet, useLocation } from 'react-router';
import { describeError } from '../api/messages';
import { useSession } from '../session/SessionContext';

export const CASE_BOUNDARY = 'Geen KLIC en geen informatie voor graafveiligheid.';

const links = [
  { to: '/', label: 'Overzicht', end: true },
  { to: '/jobs', label: 'Jobs', end: false },
  { to: '/kaart', label: 'Kaart en inzichten', end: false },
  { to: '/over', label: 'Bronnen en beperkingen', end: false },
];

export function Layout() {
  const [menuOpen, setMenuOpen] = useState(false);
  const menuId = useId();
  const main = useRef<HTMLElement>(null);
  const location = useLocation();
  const first = useRef(true);

  // Na navigatie: menu sluiten en focus naar de hoofdinhoud voor toetsenbord/schermlezer.
  useEffect(() => {
    setMenuOpen(false);
    if (first.current) { first.current = false; return; }
    main.current?.focus();
  }, [location.pathname]);

  return (
    <div className="app">
      <a className="skip-link" href="#main">Naar hoofdinhoud</a>
      <header className="app-header">
        <div className="brand">
          <span className="brand-name">NetUnify</span>
          <span className="brand-tagline">Open liggingsdata Liander · Enexis · Stedin</span>
        </div>
        <button type="button" className="menu-toggle" aria-expanded={menuOpen} aria-controls={menuId}
          onClick={() => setMenuOpen((open) => !open)}>
          Menu
        </button>
        <nav id={menuId} aria-label="Hoofdnavigatie" className={menuOpen ? 'nav nav-open' : 'nav'}>
          <ul>
            {links.map((link) => (
              <li key={link.to}><NavLink to={link.to} end={link.end}>{link.label}</NavLink></li>
            ))}
          </ul>
        </nav>
        <SessionBadge />
      </header>
      <p className="case-boundary" role="note">
        <strong>{CASE_BOUNDARY}</strong> Open data voor analyse en demonstratie; beperkte selecties, geen landelijke dekking.
      </p>
      <main id="main" ref={main} tabIndex={-1}>
        <Outlet />
      </main>
      <footer className="app-footer">
        <p>Bronnen: Liander, Enexis (via provincie Groningen) en Stedin open liggingsdata. {CASE_BOUNDARY}</p>
      </footer>
    </div>
  );
}

function SessionBadge() {
  const { session, logout } = useSession();
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState<unknown>(null);
  let text: string;
  switch (session.kind) {
    case 'loading': text = 'Sessie controleren…'; break;
    case 'authenticated': text = `${session.user.userName} (${session.user.role})`; break;
    case 'anonymous': text = 'Niet aangemeld'; break;
    case 'expired': text = 'Sessie verlopen'; break;
    case 'error': text = 'Sessiestatus onbekend'; break;
  }

  async function signOut() {
    setBusy(true);
    setFailed(null);
    try {
      await logout();
    } catch (error) {
      setFailed(error);
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="session-badge">
      <p aria-live="polite">{text}</p>
      {session.kind === 'authenticated' && (
        <button type="button" className="secondary" onClick={signOut} disabled={busy}>
          {busy ? 'Afmelden…' : 'Afmelden'}
        </button>
      )}
      {failed !== null && <p className="small" role="alert">Afmelden mislukt: {describeError(failed)}</p>}
    </div>
  );
}
