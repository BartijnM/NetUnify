import { randomBytes } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { defineConfig } from '@playwright/test';

/**
 * Browsertests tegen de echte app (backend + gebouwde frontend op één origin), gestart door de
 * testhost backend/NetUnify.E2EHost: tijdelijke database, vaste bronantwoorden (geen netwerk),
 * HTTPS met een tijdelijk certificaat en Production-instellingen. Start met: npm run e2e
 *
 * De bestanden in e2e/ draaien op volgorde in één worker: de importflow volgt het draaiboek van
 * de vaste bronnen (zie backend/NetUnify.E2EHost/FixtureSources.cs).
 */
const port = Number(process.env.NETUNIFY_E2E_PORT ?? 5288);

// Per run nieuwe wachtwoorden, alleen in het geheugen van deze run en de testhost; nooit in Git.
// De config wordt ook in de worker geladen; die erft de al gezette waarden van het hoofdproces.
process.env.NETUNIFY_E2E_ADMIN_PASSWORD ??= randomBytes(18).toString('base64url');
process.env.NETUNIFY_E2E_ANALYST_PASSWORD ??= randomBytes(18).toString('base64url');

export default defineConfig({
  testDir: './e2e',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  forbidOnly: true,
  timeout: 90_000,
  expect: { timeout: 20_000 },
  reporter: [['list']],
  use: {
    baseURL: `https://localhost:${port}`,
    // Het certificaat van de testhost is tijdelijk en zelfondertekend.
    ignoreHTTPSErrors: true,
    // Geïnstalleerde Edge: geen aparte browserdownload nodig. Elders bijvoorbeeld NETUNIFY_E2E_CHANNEL=chrome.
    channel: process.env.NETUNIFY_E2E_CHANNEL ?? 'msedge',
    locale: 'nl-NL',
    timezoneId: 'Europe/Amsterdam',
    acceptDownloads: true,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    // Softwarematige WebGL zodat de ArcGIS-kaart ook headless rendert.
    launchOptions: { args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'] },
  },
  webServer: {
    command: 'dotnet run --project ../backend/NetUnify.E2EHost/NetUnify.E2EHost.csproj',
    url: `https://localhost:${port}/health/ready`,
    ignoreHTTPSErrors: true,
    reuseExistingServer: false,
    timeout: 240_000,
    stdout: 'ignore',
    stderr: 'pipe',
    env: {
      NETUNIFY_E2E_PORT: String(port),
      NETUNIFY_E2E_DIST: fileURLToPath(new URL('./dist', import.meta.url)),
      NETUNIFY_E2E_ADMIN_PASSWORD: process.env.NETUNIFY_E2E_ADMIN_PASSWORD,
      NETUNIFY_E2E_ANALYST_PASSWORD: process.env.NETUNIFY_E2E_ANALYST_PASSWORD,
    },
  },
});
