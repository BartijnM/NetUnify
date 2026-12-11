import { expect, expectAccessible, fillLogin, login, test } from './support';

// Toegang en beveiliging op één origin. Start geen imports.

test('zonder sessie: aanmeldformulier, geen brongegevens en beveiligingskoppen', async ({ page }) => {
  const dataRequests: string[] = [];
  page.on('request', (request) => {
    const path = new URL(request.url()).pathname;
    if (/^\/api\/v1\/(sources|jobs|assets|insights)/.test(path)) dataRequests.push(path);
  });
  const response = await page.goto('/jobs');
  expect(response?.status()).toBe(200);
  const headers = response!.headers();
  expect(headers['content-security-policy']).toContain("script-src 'self'");
  expect(headers['content-security-policy']).toContain("frame-ancestors 'none'");
  expect(headers['x-frame-options']).toBe('DENY');
  expect(headers['x-content-type-options']).toBe('nosniff');

  await expect(page.getByRole('heading', { level: 1, name: 'Aanmelden' })).toBeVisible();
  await expect(page.locator('.session-badge')).toContainText('Niet aangemeld');
  await expect(page.getByRole('note')).toContainText('Geen KLIC en geen informatie voor graafveiligheid.');
  expect(dataRequests).toEqual([]);
  await expectAccessible(page);

  // De server is leidend: ook zonder UI geeft de API 401 als Problem Details.
  const api = await page.request.get('/api/v1/sources');
  expect(api.status()).toBe(401);
  expect(api.headers()['content-type']).toContain('application/problem+json');
  expect((await api.json()).code).toBe('UNAUTHORIZED');

  await page.getByRole('link', { name: 'Bronnen en beperkingen' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Bronnen en beperkingen' })).toBeVisible();
});

test('onjuist wachtwoord: één algemene melding, wachtwoordveld gewist', async ({ page }) => {
  await page.goto('/');
  await fillLogin(page, 'beheerder', 'dit is niet het wachtwoord');
  const alert = page.locator('.login [role=alert]');
  await expect(alert).toContainText('Aanmelden is niet gelukt');
  await expect(alert).toBeFocused();
  await expect(page.getByLabel('Wachtwoord')).toHaveValue('');
  await fillLogin(page, 'bestaat-niet', 'ook niet het wachtwoord');
  await expect(alert).toContainText('Aanmelden is niet gelukt');
  await expect(page.locator('.session-badge')).toContainText('Niet aangemeld');
});

test('Analyst leest gegevens, ziet geen beheeracties en de server weigert een import met 403', async ({ page, context }) => {
  await login(page, 'Analyst');
  for (const operator of ['Liander', 'Enexis', 'Stedin'])
    await expect(page.getByRole('article', { name: operator, exact: true })).toContainText('Beschikbaar');
  await expect(page.getByRole('article', { name: 'Liander (gebied)' })).toContainText('Vrij gebied op de kaart, tot 25 km² en 5000 lijnen');

  const cookies = await context.cookies();
  const session = cookies.find((c) => c.name === 'NetUnify.Session');
  expect(session).toMatchObject({ httpOnly: true, secure: true, sameSite: 'Strict' });
  expect(await page.evaluate(() => document.cookie)).not.toContain('NetUnify.Session');

  await page.getByRole('link', { name: 'Jobs' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Jobs' })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Import starten' })).toHaveCount(0);

  // Ook met een geldig CSRF-token en eigen sessie weigert de server de mutatie.
  const status = await page.evaluate(async () => {
    const { token } = await (await fetch('/api/v1/auth/csrf')).json() as { token: string };
    const response = await fetch('/api/v1/jobs', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': token, 'Idempotency-Key': crypto.randomUUID() },
      body: JSON.stringify({ sourceProfile: 'liander-lv-sample', mappingVersion: 'liander-lv-v1' }),
    });
    return response.status;
  });
  expect(status).toBe(403);

  await page.getByRole('button', { name: 'Afmelden' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Aanmelden' })).toBeVisible();
  expect((await page.request.get('/api/v1/auth/me')).status()).toBe(401);
});

test('mutatie zonder CSRF-token wordt geweigerd, ook als Admin', async ({ page }) => {
  await login(page, 'Admin');
  const status = await page.evaluate(async () => (await fetch('/api/v1/jobs', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'Idempotency-Key': crypto.randomUUID() },
    body: JSON.stringify({ sourceProfile: 'liander-lv-sample', mappingVersion: 'liander-lv-v1' }),
  })).status);
  expect(status).toBe(400);
  const jobs = await (await page.request.get('/api/v1/jobs')).json() as { items: unknown[] };
  expect(jobs.items).toEqual([]);
});
