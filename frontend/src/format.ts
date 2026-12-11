// Weergavehulpen. null betekent onbekend of niet gemeten en wordt nooit als 0 getoond.

const dateTime = new Intl.DateTimeFormat('nl-NL', {
  dateStyle: 'medium', timeStyle: 'short', timeZone: 'Europe/Amsterdam',
});
const integer = new Intl.NumberFormat('nl-NL', { maximumFractionDigits: 0 });
const decimal = new Intl.NumberFormat('nl-NL', { maximumFractionDigits: 2 });

export function formatDateTime(value: string | null | undefined): string {
  if (!value) return '—';
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? '—' : dateTime.format(date);
}

export function formatCount(value: number | null | undefined, unknown = 'onbekend'): string {
  return value === null || value === undefined ? unknown : integer.format(value);
}

export function formatPercent(value: number | null | undefined, unknown = 'n.v.t.'): string {
  return value === null || value === undefined ? unknown : `${decimal.format(value)}%`;
}

export function formatNumber(value: number | null | undefined, digits: number, unknown = 'onbekend'): string {
  if (value === null || value === undefined) return unknown;
  return new Intl.NumberFormat('nl-NL', { maximumFractionDigits: digits }).format(value);
}

/** Lengte in meters; vanaf 1 km in kilometers. */
export function formatLength(meters: number | null | undefined, unknown = 'onbekend'): string {
  if (meters === null || meters === undefined) return unknown;
  return meters >= 1000 ? `${formatNumber(meters / 1000, 2)} km` : `${formatNumber(meters, 0)} m`;
}

/** Gebiedsprofielen (B06) eindigen op '-gebied'; hun opgeslagen bbox is door de Admin gekozen, niet vast. */
export const isAreaProfile = (sourceProfile: string | null | undefined) => (sourceProfile ?? '').endsWith('-gebied');

export function formatSelection(selection: {
  kind: string; bbox?: number[] | null; limit?: number; crs: string; maxAreaKm2?: number; maxRecords?: number;
}, sourceProfile?: string): string {
  if (selection.kind === 'bbox' && selection.bbox)
    return `${isAreaProfile(sourceProfile) ? 'Gekozen' : 'Vaste'} ${selection.crs}-bbox [${selection.bbox.join(', ')}]`;
  if (selection.kind === 'area')
    return `Vrij gebied op de kaart, tot ${selection.maxAreaKm2 ?? '?'} km² en ${selection.maxRecords ?? '?'} lijnen`;
  if (selection.kind === 'firstActiveRecords') return `Eerste ${selection.limit ?? '?'} actieve records, zonder bbox`;
  return 'Onbekende selectie';
}
