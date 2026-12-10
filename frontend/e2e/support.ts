import { readFile } from 'node:fs/promises';
import AxeBuilder from '@axe-core/playwright';
import { expect, test as base, type Download, type Page } from '@playwright/test';

export { expect };

export type Role = 'Admin' | 'Analyst';
export const userNames: Record<Role, string> = { Admin: 'beheerder', Analyst: 'analist' };

function password(role: Role): string {
  const value = role === 'Admin' ? process.env.NETUNIFY_E2E_ADMIN_PASSWORD : process.env.NETUNIFY_E2E_ANALYST_PASSWORD;
  if (!value) throw new Error('Testwachtwoorden ontbreken; start via npm run e2e.');
  return value;
}

interface Guard {
  /** Paginafouten en CSP-overtredingen; aan het eind van iedere test moet dit leeg zijn. */
  problems: string[];
  /** Hosts buiten localhost waarnaar de pagina iets probeerde op te halen (geblokkeerd). */
  external: Set<string>;
}

/**
 * Iedere test: verkeer buiten localhost wordt geblokkeerd en vastgelegd. Alleen de
 * OpenStreetMap-tegelserver mag geprobeerd worden (dan verschijnt de melding over de achtergrond);
 * de tests doen zelf geen externe aanroepen. Paginafouten en CSP-overtredingen laten de test falen.
 */
export const test = base.extend<{ guard: Guard }>({
  guard: [async ({ page, context }, use) => {
    const guard: Guard = { problems: [], external: new Set() };
    await context.route('**/*', async (route) => {
      const url = new URL(route.request().url());
      if (url.hostname === 'localhost') return route.continue();
      guard.external.add(url.hostname);
      return route.abort('blockedbyclient');
    });
    page.on('pageerror', (error) => {
      const stack = error.stack ?? '';
      // Playwright meldt ook fouten uit web workers als pageerror. De ArcGIS-workers gooien een
      // AbortError zonder stackframes wanneer een filterkeuze de bronlagen vervangt en lopend werk
      // wordt afgebroken; dat is onzichtbaar voor de gebruiker. Alleen precies dat geval wordt
      // getolereerd: iedere andere fout, of een AbortError uit onze eigen code (met stackframes), faalt.
      if (error.name === 'AbortError' && !/\n\s+at /.test(stack)) return;
      guard.problems.push(`pageerror: ${error.name}: ${error.message} @ ${page.url()}\n${stack.split('\n').slice(0, 4).join('\n')}`);
    });
    page.on('console', (message) => {
      if (message.type() === 'error' && /Content Security Policy|Refused to (load|execute|apply|connect|create)/i.test(message.text()))
        guard.problems.push(`csp: ${message.text()}`);
    });
    await use(guard);
    expect(guard.problems, 'paginafouten of CSP-overtredingen').toEqual([]);
    expect([...guard.external].filter((host) => host !== 'tile.openstreetmap.org'), 'externe verzoeken').toEqual([]);
  }, { auto: true }],
});

export async function fillLogin(page: Page, userName: string, secret: string) {
  await page.getByLabel('Gebruikersnaam').fill(userName);
  await page.getByLabel('Wachtwoord').fill(secret);
  await page.getByRole('button', { name: 'Aanmelden', exact: true }).click();
}

/** Meldt aan via het echte formulier en wacht op de sessiestatus in de kop. */
export async function login(page: Page, role: Role, path = '/') {
  await page.goto(path);
  await expect(page.getByRole('heading', { level: 1, name: 'Aanmelden' })).toBeVisible();
  await fillLogin(page, userNames[role], password(role));
  await expect(page.locator('.session-badge')).toContainText(`${userNames[role]} (${role})`);
}

/** Leest een download die de app via een object-URL opslaat. */
export async function downloadText(page: Page, trigger: () => Promise<void>): Promise<{ name: string; text: string }> {
  const [download]: [Download, void] = await Promise.all([page.waitForEvent('download'), trigger()]);
  const path = await download.path();
  return { name: download.suggestedFilename(), text: await readFile(path, 'utf8') };
}

/**
 * Automatische toegankelijkheidscontrole (axe-core, WCAG 2.1 A/AA) op de huidige pagina. De
 * binnenkant van de ArcGIS-kaart is uitgesloten: die is van de SDK; de tabel ernaast is het
 * toegankelijke alternatief en wordt wel gecontroleerd.
 */
export async function expectAccessible(page: Page) {
  const results = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'])
    .exclude('.map-canvas')
    .analyze();
  const violations = results.violations.map((v) =>
    `${v.id} (${v.impact ?? 'onbekend'}): ${v.help} — ${v.nodes.map((n) => n.target.join(' ')).slice(0, 3).join(' | ')}`);
  expect(violations, `toegankelijkheid op ${page.url()}`).toEqual([]);
}

/** Geen horizontale scroll: de pagina past binnen de viewportbreedte. */
export async function expectNoHorizontalOverflow(page: Page) {
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
  expect(overflow, `horizontale overflow op ${page.url()}`).toBeLessThanOrEqual(0);
}
