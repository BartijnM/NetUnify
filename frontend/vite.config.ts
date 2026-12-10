/// <reference types="vitest/config" />
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// Tijdens ontwikkeling stuurt Vite uitsluitend API- en healthverkeer door naar de lokale
// ASP.NET Core-API. Zo blijven cookies en CSRF op één origin; er is geen brede CORS nodig.
const api = process.env.NETUNIFY_API_ORIGIN ?? 'http://localhost:5216';

export default defineConfig({
  plugins: [react()],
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
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    restoreMocks: true,
  },
});
