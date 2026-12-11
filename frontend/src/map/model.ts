import type { AssetFeature, AssetFilters } from '../api/types';

/** De drie bronlagen. Kleur én lijnstijl verschillen, zodat kleur niet het enige onderscheid is. */
export const OPERATORS = ['Liander', 'Enexis', 'Stedin'] as const;
export type Operator = (typeof OPERATORS)[number];

export const layerStyle: Record<Operator, { color: string; dash: 'solid' | 'dash' | 'dot'; dashArray: string }> = {
  Liander: { color: '#0b5cad', dash: 'solid', dashArray: '' },
  Enexis: { color: '#b34700', dash: 'dash', dashArray: '8 4' },
  Stedin: { color: '#0a7a55', dash: 'dot', dashArray: '2 3' },
};

export function isOperator(value: string | null | undefined): value is Operator {
  return (OPERATORS as readonly string[]).includes(value ?? '');
}

/** WGS84 west, zuid, oost, noord. */
export type Bbox = [number, number, number, number];

/** Wat de kaart moet tonen of waarheen hij moet zoomen. key verandert bij iedere nieuwe opdracht. */
export type FocusTarget =
  | { kind: 'all' }
  | { kind: 'source'; operator: Operator }
  | { kind: 'feature'; id: string };
export type MapFocus = FocusTarget & { key: number };

/** Contract tussen de pagina en de (lui geladen) ArcGIS-kaart; tests vervangen de kaart via dit contract. */
export interface MapViewProps {
  features: AssetFeature[];
  visible: Record<Operator, boolean>;
  focus: MapFocus;
  /** Het gekozen analysegebied, als omlijning op de kaart. */
  bbox: Bbox | null;
  onExtentChange: (extent: Bbox) => void;
  onBasemapUnavailable: () => void;
}

// Grenzen van de API (B05): NL-demo, span maximaal 0,1 graad per as.
const LIMITS = { minLon: 3, maxLon: 8, minLat: 50, maxLat: 54, maxSpan: 0.1 };

export type BboxCheck = { ok: true; bbox: Bbox } | { ok: false; reason: 'TOO_LARGE' | 'OUTSIDE' | 'INVALID' };

/**
 * Maakt van een kaartuitsnede een geldige API-bbox: zes decimalen, naar binnen afgerond zodat de
 * span nooit groter wordt, en binnen de demogrenzen. Geen stille verkleining van een te groot gebied.
 */
export function toApiBbox(extent: Bbox): BboxCheck {
  const [w, s, e, n] = extent;
  if (![w, s, e, n].every(Number.isFinite) || w >= e || s >= n) return { ok: false, reason: 'INVALID' };
  const bbox: Bbox = [ceil6(w), ceil6(s), floor6(e), floor6(n)];
  if (bbox[0] >= bbox[2] || bbox[1] >= bbox[3]) return { ok: false, reason: 'INVALID' };
  if (bbox[2] - bbox[0] > LIMITS.maxSpan + 1e-9 || bbox[3] - bbox[1] > LIMITS.maxSpan + 1e-9) {
    return { ok: false, reason: 'TOO_LARGE' };
  }
  if (bbox[0] < LIMITS.minLon || bbox[2] > LIMITS.maxLon || bbox[1] < LIMITS.minLat || bbox[3] > LIMITS.maxLat) {
    return { ok: false, reason: 'OUTSIDE' };
  }
  return { ok: true, bbox };
}

/** Geschatte oppervlakte van een WGS84-kader in km² (lokale benadering, ruim genoeg voor de NL-demo). */
export function approxAreaKm2([w, s, e, n]: Bbox): number {
  const midLat = ((s + n) / 2) * (Math.PI / 180);
  return ((e - w) * 111.32 * Math.cos(midLat)) * ((n - s) * 110.574);
}

// De server rekent het gebied om naar een RD-kader dat het WGS84-kader omsluit; dat is iets groter.
const AREA_MARGIN = 1.03;

export type AreaCheck =
  | { ok: true; bbox: Bbox; km2: number }
  | { ok: false; reason: 'TOO_LARGE' | 'OUTSIDE' | 'INVALID'; km2: number | null };

/**
 * Kaartuitsnede als importgebied (B06): naar binnen afgerond op zes decimalen, binnen NL en
 * (met marge) niet groter dan maxKm2. De server controleert de echte RD-oppervlakte opnieuw.
 */
export function toImportArea(extent: Bbox, maxKm2: number): AreaCheck {
  const [w, s, e, n] = extent;
  if (![w, s, e, n].every(Number.isFinite) || w >= e || s >= n) return { ok: false, reason: 'INVALID', km2: null };
  const bbox: Bbox = [ceil6(w), ceil6(s), floor6(e), floor6(n)];
  if (bbox[0] >= bbox[2] || bbox[1] >= bbox[3]) return { ok: false, reason: 'INVALID', km2: null };
  // Eerst de grootte: uitgezoomd is 'zoom verder in' het nuttige advies, ook als de rand buiten NL valt.
  const km2 = approxAreaKm2(bbox);
  if (km2 * AREA_MARGIN > maxKm2) return { ok: false, reason: 'TOO_LARGE', km2 };
  if (bbox[0] < LIMITS.minLon || bbox[2] > LIMITS.maxLon || bbox[1] < LIMITS.minLat || bbox[3] > LIMITS.maxLat) {
    return { ok: false, reason: 'OUTSIDE', km2: null };
  }
  return { ok: true, bbox, km2 };
}

const ceil6 = (v: number) => Math.ceil(v * 1e6) / 1e6;
const floor6 = (v: number) => Math.floor(v * 1e6) / 1e6;

export function formatBbox(bbox: Bbox): string {
  return bbox.map((v) => v.toFixed(6)).join(',');
}

/** Leest alleen bekende, geldige filterwaarden uit de URL; al het andere wordt genegeerd. */
export function readFilters(params: URLSearchParams): AssetFilters {
  const filters: AssetFilters = {};
  const operator = params.get('operator');
  if (isOperator(operator)) filters.operator = operator;
  const voltageClass = params.get('voltageClass');
  if (voltageClass === 'LV' || voltageClass === 'MV') filters.voltageClass = voltageClass;
  const material = params.get('material');
  if (material && material.length <= 128) filters.material = material;
  const bbox = parseBbox(params.get('bbox'));
  if (bbox) filters.bbox = bbox;
  const jobId = params.get('jobId');
  if (jobId && /^[0-9a-fA-F-]{36}$/.test(jobId)) filters.jobId = jobId.toLowerCase();
  return filters;
}

function parseBbox(value: string | null): Bbox | null {
  if (!value || !/^-?\d+(\.\d+)?(,-?\d+(\.\d+)?){3}$/.test(value)) return null;
  const parts = value.split(',').map(Number) as Bbox;
  const check = toApiBbox(parts);
  return check.ok ? check.bbox : null;
}

export const voltageClassLabels: Record<string, string> = { LV: 'Laagspanning (LS)', MV: 'Middenspanning (MS)' };

/** WGS84-omhullende van features, om naar een bron of alle lagen te zoomen. */
export function featureExtent(features: AssetFeature[]): Bbox | null {
  let w = Infinity, s = Infinity, e = -Infinity, n = -Infinity;
  for (const feature of features) {
    for (const line of feature.geometry.coordinates) {
      for (const [x, y] of line) {
        if (x === undefined || y === undefined) continue;
        w = Math.min(w, x); e = Math.max(e, x); s = Math.min(s, y); n = Math.max(n, y);
      }
    }
  }
  return Number.isFinite(w) ? [w, s, e, n] : null;
}
