import type { Page } from '@playwright/test';
import { expect, expectAccessible, expectNoHorizontalOverflow, login, test } from './support';

/**
 * Toegankelijkheid en kleine schermen op de schermen met echte gegevens. Draait na de importflow,
 * zodat jobs, quarantaine, kaart en inzichten gevuld zijn.
 */

async function jobIds(page: Page): Promise<{ succeeded: string; failed: string }> {
  const response = await page.request.get('/api/v1/jobs?limit=50');
  const { items } = await response.json() as { items: { jobId: string; status: string; operator: string }[] };
  const succeeded = items.find((j) => j.status === 'succeeded' && j.operator === 'Liander')?.jobId;
  const failed = items.find((j) => j.status === 'failed')?.jobId;
  if (!succeeded || !failed) throw new Error('Draai eerst de importflow (2-importflow.spec.ts).');
  return { succeeded, failed };
}

/** Wacht tot de pagina geen laadmeldingen meer toont. */
async function settled(page: Page) {
  await expect(page.getByRole('status').filter({ hasText: /laden…|controleren…/ })).toHaveCount(0);
}

test('toegankelijkheid (WCAG 2.1 A/AA, axe-core) op alle schermen als Admin', async ({ page }) => {
  await login(page, 'Admin');
  const { succeeded, failed } = await jobIds(page);
  for (const path of ['/', '/jobs', `/jobs/${succeeded}`, `/jobs/${failed}`, '/kaart', '/over', '/bestaat-niet']) {
    await page.goto(path);
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    await settled(page);
    if (path === '/kaart') {
      await expect(page.getByRole('heading', { name: 'Inzichten', exact: true })).toBeVisible();
      await page.getByText(/^Assets als tabel/).click();
    }
    await expectAccessible(page);
  }
});

for (const width of [600, 390]) {
  test(`kleine schermen (${width} px): menu, casusgrens en geen horizontale scroll`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 });
    await login(page, 'Analyst');
    const { succeeded } = await jobIds(page);
    for (const path of ['/', '/jobs', `/jobs/${succeeded}`, '/kaart', '/over']) {
      await page.goto(path);
      await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
      await settled(page);
      await expect(page.getByRole('note').first()).toContainText('Geen KLIC en geen informatie voor graafveiligheid.');
      await expectNoHorizontalOverflow(page);
    }

    const menu = page.getByRole('button', { name: 'Menu' });
    await expect(menu).toBeVisible();
    await expect(menu).toHaveAttribute('aria-expanded', 'false');
    await menu.click();
    await expect(menu).toHaveAttribute('aria-expanded', 'true');
    await page.getByRole('navigation', { name: 'Hoofdnavigatie' }).getByRole('link', { name: 'Jobs' }).click();
    await expect(page.getByRole('heading', { level: 1, name: 'Jobs' })).toBeVisible();
    await expect(menu).toHaveAttribute('aria-expanded', 'false');
    await expect(page.locator('main')).toBeFocused();
  });
}
