import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { StrictMode } from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { describe, expect, it } from 'vitest';
import { routes } from '../App';
import { SessionProvider } from './SessionContext';
import { emptyInsights, fakeApi, json, liander, problem, type Handler } from '../test/fakeApi';

/** Nep-server: de sessie bestaat alleen als vlag in de test; de app kiest zelf nooit een rol. */
function renderApp(extra: Record<string, Handler> = {}, initial: 'anonymous' | 'Analyst' | 'Admin' = 'anonymous', path = '/') {
  const server = {
    user: initial === 'anonymous' ? null as null | { userName: string; role: string } : { userName: 'analist', role: initial },
    tokens: 0,
  };
  const handlers: Record<string, Handler> = {
    'GET /api/v1/auth/me': () => (server.user ? json(server.user) : problem(401, 'UNAUTHORIZED')),
    'GET /api/v1/auth/csrf': () => json({ token: `token-${++server.tokens}` }),
    'GET /api/v1/sources': () => (server.user ? json({ items: [liander] }) : problem(401, 'UNAUTHORIZED')),
    'GET /api/v1/insights': () => (server.user ? json(emptyInsights) : problem(401, 'UNAUTHORIZED')),
    ...extra,
  };
  const { api, fetch } = fakeApi(handlers);
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  // StrictMode zoals in main.tsx: effecten draaien dubbel, wat fouten in opruimlogica blootlegt.
  render(<StrictMode><SessionProvider api={api}><RouterProvider router={router} /></SessionProvider></StrictMode>);
  const calls = (key: string) => fetch.mock.calls.filter(([p, init]) => `${init?.method ?? 'GET'} ${p}` === key);
  return { server, fetch, calls };
}

const header = (init: RequestInit | undefined, name: string) => new Headers(init?.headers).get(name);

async function fillIn(user: ReturnType<typeof userEvent.setup>, userName: string, password: string) {
  // Plakken in plaats van typen per teken: houdt de test snel als alle testbestanden parallel draaien.
  await user.click(await screen.findByLabelText('Gebruikersnaam'));
  await user.paste(userName);
  await user.click(screen.getByLabelText('Wachtwoord'));
  await user.paste(password);
  await user.click(screen.getByRole('button', { name: 'Aanmelden' }));
}

describe('aanmelden', () => {
  it('meldt aan met CSRF-token en toont daarna dezelfde pagina met rol', async () => {
    const user = userEvent.setup();
    let body: unknown = null;
    const ctx = renderApp({
      'POST /api/v1/auth/login': (init) => {
        body = JSON.parse(String(init?.body));
        expect(header(init, 'X-CSRF-TOKEN')).toBe('token-1');
        ctx.server.user = { userName: 'beheerder', role: 'Admin' };
        return json(ctx.server.user);
      },
    });
    const passwordField = await screen.findByLabelText('Wachtwoord');
    expect(passwordField).toHaveAttribute('type', 'password');
    expect(passwordField).toHaveAttribute('autocomplete', 'current-password');
    await fillIn(user, 'Beheerder', 'een lang demowachtwoord');

    expect(await screen.findByRole('article', { name: 'Liander' })).toBeInTheDocument();
    expect(screen.getByText('beheerder (Admin)')).toBeInTheDocument();
    expect(body).toEqual({ userName: 'Beheerder', password: 'een lang demowachtwoord' });
    expect(screen.queryByRole('heading', { name: 'Aanmelden' })).not.toBeInTheDocument();
  });

  it('geeft één algemene melding bij onjuiste gegevens en wist het wachtwoord', async () => {
    const user = userEvent.setup();
    renderApp({ 'POST /api/v1/auth/login': () => problem(401, 'INVALID_CREDENTIALS', 'trace-login') });
    await fillIn(user, 'analist', 'verkeerd wachtwoord');
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Aanmelden is niet gelukt');
    expect(alert).toHaveTextContent('tijdelijk geblokkeerd');
    expect(alert).not.toHaveTextContent('trace-login');
    await waitFor(() => expect(alert).toHaveFocus());
    expect(screen.getByLabelText('Wachtwoord')).toHaveValue('');
    expect(screen.getByLabelText('Gebruikersnaam')).toHaveValue('analist');
    expect(screen.getByText('Niet aangemeld')).toBeInTheDocument();
  });

  it('meldt te veel pogingen met de wachttijd van de server', async () => {
    const user = userEvent.setup();
    renderApp({
      'POST /api/v1/auth/login': () => json({ status: 429, code: 'TOO_MANY_ATTEMPTS', traceId: 't' }, 429, { 'Retry-After': '60' }),
    });
    await fillIn(user, 'analist', 'een lang demowachtwoord');
    expect(await screen.findByRole('alert')).toHaveTextContent('Te veel aanmeldpogingen vanaf dit adres. Probeer het over 60 seconden opnieuw.');
  });

  it('voorkomt dubbel versturen terwijl de aanmelding loopt', async () => {
    const user = userEvent.setup();
    let release: (r: Response) => void = () => {};
    const ctx = renderApp({ 'POST /api/v1/auth/login': () => new Promise<Response>((resolve) => { release = resolve; }) });
    await fillIn(user, 'analist', 'een lang demowachtwoord');
    const busy = screen.getByRole('button', { name: 'Bezig met aanmelden…' });
    expect(busy).toBeDisabled();
    await user.click(busy);
    expect(ctx.calls('POST /api/v1/auth/login')).toHaveLength(1);
    release(problem(401, 'INVALID_CREDENTIALS'));
    expect(await screen.findByRole('alert')).toBeInTheDocument();
  });
});

describe('afmelden en verlopen sessie', () => {
  it('meldt af met CSRF en haalt na een identiteitswissel een nieuw token op', async () => {
    const user = userEvent.setup();
    const ctx = renderApp({
      'POST /api/v1/auth/logout': (init) => {
        expect(header(init, 'X-CSRF-TOKEN')).toBe('token-1');
        ctx.server.user = null;
        return new Response(null, { status: 204 });
      },
      'POST /api/v1/auth/login': (init) => {
        expect(header(init, 'X-CSRF-TOKEN')).toBe('token-2');
        ctx.server.user = { userName: 'analist', role: 'Analyst' };
        return json(ctx.server.user);
      },
    }, 'Analyst');
    expect(await screen.findByRole('article', { name: 'Liander' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Afmelden' }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Aanmelden' })).toBeInTheDocument();
    expect(screen.getByText('Niet aangemeld')).toBeInTheDocument();

    await fillIn(user, 'analist', 'een lang demowachtwoord');
    expect(await screen.findByText('analist (Analyst)')).toBeInTheDocument();
    expect(ctx.calls('GET /api/v1/auth/csrf')).toHaveLength(2);
  });

  it('eindigt ook anoniem als de sessie bij afmelden al verlopen was', async () => {
    const user = userEvent.setup();
    renderApp({ 'POST /api/v1/auth/logout': () => problem(401, 'UNAUTHORIZED') }, 'Analyst');
    await user.click(await screen.findByRole('button', { name: 'Afmelden' }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Aanmelden' })).toBeInTheDocument();
  });

  it('blijft aangemeld en meldt een fout als afmelden de server niet bereikt', async () => {
    const user = userEvent.setup();
    renderApp({ 'POST /api/v1/auth/logout': () => { throw new TypeError('Failed to fetch'); } }, 'Analyst');
    await user.click(await screen.findByRole('button', { name: 'Afmelden' }));
    expect(await screen.findByText(/Afmelden mislukt: De NetUnify-server is niet bereikbaar/)).toBeInTheDocument();
    expect(screen.getByText('analist (Analyst)')).toBeInTheDocument();
  });

  it('vraagt opnieuw om aanmelden als de server midden in gebruik 401 geeft', async () => {
    const user = userEvent.setup();
    const ctx = renderApp({
      'POST /api/v1/auth/login': () => {
        ctx.server.user = { userName: 'analist', role: 'Analyst' };
        return json(ctx.server.user);
      },
    }, 'Analyst', '/jobs');
    expect(await screen.findByText('analist (Analyst)')).toBeInTheDocument();
    ctx.server.user = null; // de servercookie verloopt (30 minuten) of wordt elders beëindigd

    const nav = screen.getByRole('navigation', { name: 'Hoofdnavigatie' });
    await user.click(within(nav).getByRole('link', { name: 'Overzicht' }));
    expect(await screen.findByText('Uw sessie is verlopen of beëindigd. Meld u opnieuw aan.')).toBeInTheDocument();
    expect(screen.getByText('Sessie verlopen')).toBeInTheDocument();

    await fillIn(user, 'analist', 'een lang demowachtwoord');
    expect(await screen.findByRole('article', { name: 'Liander' })).toBeInTheDocument();
  });
});
