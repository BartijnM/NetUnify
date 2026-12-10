/// <reference types="vitest/config" />
import { cpSync, createReadStream, statSync } from 'node:fs';
import { extname, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { defineConfig, type Plugin } from 'vite';
import react from '@vitejs/plugin-react';

// Tijdens ontwikkeling stuurt Vite uitsluitend API- en healthverkeer door naar de lokale
// ASP.NET Core-API. Zo blijven cookies en CSRF op één origin; er is geen brede CORS nodig.
const api = process.env.NETUNIFY_API_ORIGIN ?? 'http://localhost:5216';

/** Publiek pad van de ArcGIS-assets (workers, vertalingen) op dezelfde origin; zie src/map/ArcGisMap.tsx. */
const ARCGIS_ASSETS_PATH = '/arcgis-assets';
const arcgisAssets = fileURLToPath(new URL('./node_modules/@arcgis/core/assets', import.meta.url));

const contentTypes: Record<string, string> = {
  '.js': 'text/javascript', '.json': 'application/json', '.css': 'text/css', '.wasm': 'application/wasm',
  '.png': 'image/png', '.svg': 'image/svg+xml', '.woff': 'font/woff', '.woff2': 'font/woff2',
  '.pbf': 'application/x-protobuf', '.wsv': 'application/octet-stream',
};

/**
 * Serveert de ArcGIS-assets zelf in plaats van via de Esri-CDN: in dev rechtstreeks uit
 * node_modules (alleen bestanden binnen die map), bij de build als kopie in dist.
 */
function selfHostedArcgisAssets(): Plugin {
  let outDir = 'dist';
  return {
    name: 'netunify-arcgis-assets',
    configResolved(config) { outDir = resolve(config.root, config.build.outDir); },
    configureServer(server) {
      server.middlewares.use(ARCGIS_ASSETS_PATH, (req, res, next) => {
        const relative = decodeURIComponent((req.url ?? '/').split('?')[0] ?? '/');
        const file = resolve(arcgisAssets, `.${relative}`);
        if (!file.startsWith(arcgisAssets + sep)) { res.statusCode = 403; res.end(); return; }
        try {
          if (!statSync(file).isFile()) { next(); return; }
        } catch { res.statusCode = 404; res.end(); return; }
        res.setHeader('Content-Type', contentTypes[extname(file)] ?? 'application/octet-stream');
        createReadStream(file).pipe(res);
      });
    },
    closeBundle() {
      cpSync(arcgisAssets, resolve(outDir, `.${ARCGIS_ASSETS_PATH}`), { recursive: true });
    },
  };
}

export default defineConfig(({ mode }) => ({
  plugins: [react(), ...(mode === 'test' ? [] : [selfHostedArcgisAssets()])],
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': { target: api, changeOrigin: false },
      '/health': { target: api, changeOrigin: false },
    },
  },
  build: {
    outDir: 'dist',
    sourcemap: false,
    // De ArcGIS-kaart wordt pas op /kaart geladen als aparte chunk; die is groot van zichzelf.
    chunkSizeWarningLimit: 4000,
  },
  test: {
    // Alleen componenttests; de browsertests in e2e/ draaien met Playwright (npm run e2e).
    include: ['src/**/*.test.{ts,tsx}'],
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    restoreMocks: true,
  },
}));
