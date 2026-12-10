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

export function formatSelection(selection: { kind: string; bbox: number[] | null; limit?: number; crs: string }): string {
  if (selection.kind === 'bbox' && selection.bbox) return `Vaste ${selection.crs}-bbox [${selection.bbox.join(', ')}]`;
  if (selection.kind === 'firstActiveRecords') return `Eerste ${selection.limit ?? '?'} actieve records, zonder bbox`;
  return 'Onbekende selectie';
}
