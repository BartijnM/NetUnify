import type { Page } from '@playwright/test';
import { downloadText, expect, fillLogin, login, test } from './support';

/**
 * Volledige importflow in de echte app. De bronnen antwoorden volgens het vaste draaiboek van de
 * testhost (backend/NetUnify.E2EHost/FixtureSources.cs); dit zijn verzonnen testlijnen, geen live
 * broncontrole. De tests bouwen op elkaar voort en draaien daarom serieel.
 */
test.describe.configure({ mode: 'serial' });

const jobIdFrom = (page: Page) => /\/jobs\/([0-9a-f-]{36})$/.exec(new URL(page.url()).pathname)?.[1] ?? '';
const badge = (page: Page) => page.locator('[aria-live=polite]').filter({ hasText: 'Status:' }).locator('.badge');

let firstLianderJob = '';

async function startImport(page: Page, operator: string) {
  await page.goto('/jobs');
  await page.getByRole('radio', { name: new RegExp(`^${operator}`) }).check();
  await expect(page.locator('.notice')).toContainText(`echte bronaanroep voor ${operator}`);
  await page.getByRole('button', { name: 'Import starten' }).click();
  await expect(page).toHaveURL(/\/jobs\/[0-9a-f-]{36}$/);
  await expect(page.getByRole('heading', { level: 1, name: `Import ${operator}` })).toBeVisible();
}

test('Admin importeert Liander: tellingen, quarantaine, audit en beide exports', async ({ page }) => {
  await login(page, 'Admin');
  await startImport(page, 'Liander');
  firstLianderJob = jobIdFrom(page);
  await expect(badge(page)).toHaveText('Geslaagd');
  const facts = page.locator('dl.facts');
  await expect(facts).toContainText('gelezen 6, geaccepteerd 5, quarantaine 1');
  await expect(facts).toContainText('liander-lv-sample · mapping liander-lv-v1');
  await expect(facts).toContainText('Opgeslagen en gepubliceerd');

  const quarantine = page.getByRole('table', { name: 'Records in quarantaine' });
  await expect(quarantine.getByRole('row')).toHaveCount(2);
  await expect(quarantine).toContainText('Bron-ID ontbreekt');
  await expect(page.locator('ol.audit')).toContainText('Geslaagd en gepubliceerd');
  await expect(page.locator('ol.audit')).toContainText('door beheerder');

  const geojson = await downloadText(page, () => page.getByRole('button', { name: 'Download GeoJSON' }).click());
  expect(geojson.name).toBe(`netunify-${firstLianderJob}.geojson`);
  const collection = JSON.parse(geojson.text) as { type: string; features: { properties: { sourceRecordId: string }; geometry: { coordinates: number[][][] } }[] };
  expect(collection.type).toBe('FeatureCollection');
  expect(collection.features.map((f) => f.properties.sourceRecordId).sort()).toEqual(['91001', '91002', '91003', '91004', '91005']);
  // WGS84 met lengtegraad vóór breedtegraad: het testpunt RD (210660, 467820) ligt bij ca. 6,20° O / 52,20° N.
  const first = collection.features.find((f) => f.properties.sourceRecordId === '91001')!;
  const [lon, lat] = first.geometry.coordinates[0]![0]!;
  expect(lon).toBeCloseTo(6.20, 1);
  expect(lat).toBeCloseTo(52.20, 1);

  const csv = await downloadText(page, () => page.getByRole('button', { name: 'Download CSV' }).click());
  expect(csv.name).toMatch(/\.csv$/);
  const lines = csv.text.trim().split(/\r?\n/);
  expect(lines).toHaveLength(2);
  expect(lines[1]).toContain('SOURCE_ID_MISSING');
});

test('Enexis-bronfout geeft een mislukte job; retry is een nieuwe poging die slaagt', async ({ page }) => {
  await login(page, 'Admin');
  await startImport(page, 'Enexis');
  const failed = jobIdFrom(page);
  await expect(badge(page)).toHaveText('Mislukt');
  await expect(page.getByRole('note').filter({ hasText: 'De bron was niet bereikbaar' })).toBeVisible();
  await expect(page.locator('dl.facts')).toContainText('Geen beschikbaar resultaat');
  await expect(page.getByRole('button', { name: 'Download GeoJSON' })).toBeDisabled();
  await expect(page.getByText('Geen definitieve quarantaine: deze poging is niet geslaagd.')).toBeVisible();

  await page.getByRole('button', { name: 'Opnieuw proberen (nieuwe poging)' }).click();
  await expect.poll(() => jobIdFrom(page)).not.toBe(failed);
  await expect(badge(page)).toHaveText('Geslaagd');
  await expect(page.locator('dl.facts')).toContainText('gelezen 4, geaccepteerd 4, quarantaine 0');
  await expect(page.getByRole('link', { name: 'vorige poging' })).toHaveAttribute('href', `/jobs/${failed}`);
  await expect(page.locator('ol.audit')).toContainText('Aangevraagd als herhaling');
});

test('Stedin importeert de eerste drie actieve records uit lokale bestanden', async ({ page }) => {
  await login(page, 'Admin');
  await startImport(page, 'Stedin');
  await expect(badge(page)).toHaveText('Geslaagd');
  await expect(page.locator('dl.facts')).toContainText('gelezen 3, geaccepteerd 3, quarantaine 0');
  await expect(page.locator('dl.facts')).toContainText('Eerste 3 actieve records');
});

test('annuleren tijdens een lopende bronaanroep; de vorige publicatie blijft gelden', async ({ page }) => {
  await login(page, 'Admin');
  await startImport(page, 'Liander');
  await expect(badge(page)).toHaveText('Bezig');
  await expect(page.getByText('Bezig is nog geen publicatie')).toBeVisible();
  await page.getByRole('button', { name: 'Import annuleren' }).click();
  await page.getByRole('button', { name: 'Bevestig annuleren' }).click();
  await expect(badge(page)).toHaveText('Geannuleerd');
  await expect(page.locator('ol.audit')).toContainText('Annuleringsverzoek geregistreerd');
  await expect(page.getByRole('button', { name: 'Opnieuw proberen (nieuwe poging)' })).toBeVisible();

  await page.goto('/kaart');
  const card = page.getByRole('article', { name: 'Bron Liander' });
  await expect(card).toContainText('Huidige publicatie');
  await expect(card.getByRole('link', { name: firstLianderJob })).toBeVisible();
});

test('kaart en inzichten tonen de drie gepubliceerde bronnen met filters en tabel', async ({ page }) => {
  await login(page, 'Analyst', '/kaart');
  const layers = page.getByRole('group', { name: 'Bronlagen' });
  await expect(layers).toContainText('5 assets');
  await expect(layers).toContainText('4 assets');
  await expect(layers).toContainText('3 assets');
  await expect(page.locator('.map-failed')).toHaveCount(0);
  await expect(page.locator('.map-canvas canvas').first()).toBeVisible();
  // De tegelserver is in de test geblokkeerd: de pagina meldt dat en de eigen lagen blijven.
  await expect(page.getByText('De achtergrondkaart (OpenStreetMap) is niet bereikbaar.')).toBeVisible();

  await page.getByText(/^Assets als tabel/).click();
  await expect(page.getByText('Assets als tabel (12 zichtbaar van 12)')).toBeVisible();
  const enexisUnknown = page.getByRole('row').filter({ hasText: '72004' });
  await expect(enexisUnknown).toContainText('onbekend');

  for (const operator of ['Liander', 'Enexis', 'Stedin'])
    await expect(page.getByRole('article', { name: `Bron ${operator}` })).toContainText('Huidige publicatie');
  await expect(page.getByRole('heading', { name: 'Inzichten', exact: true })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Importkwaliteit' })).toBeVisible();

  await page.getByRole('button', { name: 'Toon op kaart: Liander 91001' }).click();
  await expect(page.locator('.map-canvas')).toContainText('91001');

  await page.getByRole('combobox', { name: 'Bron', exact: true }).selectOption('Enexis');
  await expect(page).toHaveURL(/operator=Enexis/);
  await expect(page.getByText('Assets als tabel (4 zichtbaar van 4)')).toBeVisible();

  const geojson = await downloadText(page, () =>
    page.getByRole('article', { name: 'Bron Enexis' }).getByRole('button', { name: 'GeoJSON van deze import' }).click());
  expect((JSON.parse(geojson.text) as { features: unknown[] }).features).toHaveLength(4);
});

test('Admin importeert een zelf gekozen kaartgebied (B06) naast de vaste selectie', async ({ page }) => {
  await login(page, 'Admin', '/kaart');
  const panel = page.getByRole('region', { name: 'Importeer dit gebied' });
  await expect(panel).toContainText('Maximaal 25 km² en 5000 lijnen per import');
  // Uitgezoomd (heel Nederland) is het gebied te groot; ingezoomd op de Liander-lijnen past het.
  await page.getByRole('button', { name: 'Zoom naar Liander' }).click();
  await expect(panel).toContainText(/Huidige uitsnede: ongeveer [\d,]+ km²/);
  await expect(panel.getByRole('alert')).toHaveCount(0);
  await panel.getByRole('button', { name: 'Importeer Liander' }).click();
  await expect(page).toHaveURL(/\/jobs\/[0-9a-f-]{36}$/);
  await expect(badge(page)).toHaveText('Geslaagd');
  const facts = page.locator('dl.facts');
  await expect(facts).toContainText('gelezen 6, geaccepteerd 5, quarantaine 1');
  await expect(facts).toContainText('liander-lv-gebied · mapping liander-lv-v1');
  await expect(facts).toContainText('Gekozen EPSG:28992-bbox');

  await page.goto('/kaart');
  await expect(page.getByRole('article', { name: 'Bron Liander (gebied)' })).toContainText('Huidige publicatie');
  await expect(page.getByRole('article', { name: 'Bron Liander', exact: true })).toContainText('Vaste EPSG:28992-bbox');
  await expect(page.getByText(/meerdere imports gepubliceerd/)).toBeVisible();
});

test('verlopen sessie: de volgende aanvraag vraagt opnieuw om aanmelden', async ({ page, context }) => {
  await login(page, 'Admin', '/jobs');
  await expect(page.getByRole('table', { name: 'Importjobs' })).toBeVisible();
  // Zoals na 30 minuten of na afmelden in een ander tabblad: de sessiecookie geldt niet meer.
  await context.clearCookies({ name: 'NetUnify.Session' });
  await page.getByRole('button', { name: 'Vernieuwen' }).click();
  await expect(page.getByText('Uw sessie is verlopen of beëindigd. Meld u opnieuw aan.')).toBeVisible();
  await expect(page.locator('.session-badge')).toContainText('Sessie verlopen');

  await fillLogin(page, 'beheerder', process.env.NETUNIFY_E2E_ADMIN_PASSWORD!);
  await expect(page.getByRole('table', { name: 'Importjobs' })).toBeVisible();
  // Zes pogingen: Liander, Enexis (mislukt), Enexis (retry), Stedin, Liander (geannuleerd), Liander-gebied, plus de kopregel.
  await expect(page.getByRole('table', { name: 'Importjobs' }).getByRole('row')).toHaveCount(7);
});
