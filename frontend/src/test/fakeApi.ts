import { vi } from 'vitest';
import { ApiClient } from '../api/client';
import { NetUnifyApi } from '../api/netunify';

/**
 * Testidentity-adapter: een nep-fetch die alleen in tests bestaat. De app zelf kent geen
 * manier om een identiteit of rol te kiezen; de echte server bepaalt die.
 */
export type Handler = (init: RequestInit | undefined, path: string) => Response | Promise<Response>;

export function json(body: unknown, status = 200, headers: Record<string, string> = {}): Response {
  const type = status >= 400 ? 'application/problem+json' : 'application/json';
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': type, ...headers } });
}

export function problem(status: number, code: string, traceId = 'trace-123'): Response {
  return json({ type: 'about:blank', title: 'NetUnify request failed', status, code, traceId }, status);
}

export function fakeFetch(handlers: Record<string, Handler>) {
  return vi.fn(async (input: string, init?: RequestInit) => {
    const path = input.split('?')[0] ?? input;
    const handler = handlers[`${init?.method ?? 'GET'} ${path}`];
    if (!handler) return problem(404, 'NOT_FOUND');
    return handler(init, input);
  });
}

export function fakeApi(handlers: Record<string, Handler>) {
  const fetch = fakeFetch(handlers);
  return { api: new NetUnifyApi(new ApiClient(fetch)), fetch };
}

export const liander = {
  sourceProfile: 'liander-lv-sample', operator: 'Liander', dataset: 'Liander_Open_Data_Elektra/112',
  discipline: 'electricity', mappingVersion: 'liander-lv-v1',
  selection: { kind: 'bbox', crs: 'EPSG:28992', bbox: [210650, 467800, 210850, 468000] },
  preservesFullGeometry: true, available: true, unavailableReason: null,
  attribution: { name: 'Liander open data', url: 'https://www.liander.nl/over-ons/open-data' },
};

export const stedin = {
  ...liander, sourceProfile: 'stedin-mv-sample', operator: 'Stedin', dataset: 'Stedin/Middenspanningsverbindingen',
  mappingVersion: 'stedin-mv-v1', selection: { kind: 'firstActiveRecords', crs: 'EPSG:28992', limit: 3, bbox: null },
  available: false, unavailableReason: 'SOURCE_FILES_MISSING',
  attribution: { name: 'Stedin open liggingsdata', url: 'https://www.stedin.net/' },
};

export const emptyInsights = {
  filters: {}, snapshots: [], importQuality: [],
  selection: { assetCount: 0, fullGeometryLengthMeters: 0, operators: [], voltageClasses: [], voltageKv: [], materials: [], notes: [] },
  density: { combined: { snapshotId: null, sourceProfile: null, clippedLengthMeters: null, areaKm2: null, metersPerKm2: null, area: null, nullReason: 'NO_SNAPSHOT' }, bySource: [] },
  notes: ['NO_PUBLISHED_SNAPSHOT'],
};
