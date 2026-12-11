import type { JobStatus } from '../api/types';

export const statusLabels: Record<JobStatus, string> = {
  queued: 'Wachtend',
  running: 'Bezig',
  succeeded: 'Geslaagd',
  failed: 'Mislukt',
  cancelled: 'Geannuleerd',
};

export const activeStatuses: readonly JobStatus[] = ['queued', 'running'];
export const isActive = (status: JobStatus) => activeStatuses.includes(status);

/** Veilige uitleg bij opgeslagen jobfoutcodes; nooit ruwe brontekst. */
const jobErrors: Record<string, string> = {
  SOURCE_HTTP_ERROR: 'De bron was niet bereikbaar of antwoordde niet binnen 30 seconden.',
  SOURCE_INVALID_RESPONSE: 'De bron gaf een onbruikbaar of te groot antwoord; er is niets gepubliceerd.',
  SOURCE_FILES_MISSING: 'De lokale bronbestanden ontbreken.',
  SOURCE_UNAVAILABLE: 'Het bronprofiel is niet (meer) beschikbaar.',
  SELECTION_TOO_LARGE: 'Het gekozen gebied bevat meer dan 5000 lijnen; er is niets gepubliceerd. Kies een kleiner gebied.',
  MAPPING_VERSION_UNSUPPORTED: 'De vastgelegde mappingversie wordt niet meer ondersteund.',
  JOB_TIMEOUT: 'De import duurde langer dan 120 seconden en is gestopt.',
  WORKER_INTERRUPTED: 'De verwerking werd onderbroken (bijvoorbeeld door een herstart van de server).',
  IMPORT_FAILED: 'De import is mislukt.',
};

export function describeJobError(code: string | null): string | null {
  if (!code) return null;
  return jobErrors[code] ?? `De import is mislukt (${code}).`;
}

const reasons: Record<string, string> = {
  SOURCE_ID_MISSING: 'Bron-ID ontbreekt',
  SOURCE_ID_INVALID: 'Bron-ID ongeldig',
  SOURCE_ID_DUPLICATE: 'Bron-ID komt meer dan eens voor',
  GEOMETRY_PATHS_MISSING: 'Lijnpaden ontbreken',
  GEOMETRY_PATH_TOO_SHORT: 'Lijnpad heeft te weinig punten',
  GEOMETRY_COORDINATE_INVALID: 'Ongeldige coördinaat',
  GEOMETRY_POINTS_IDENTICAL: 'Lijn zonder verschillende punten',
  GEOMETRY_TYPE_INVALID: 'Ongeldig geometrietype',
  GEOMETRY_CRS_INVALID: 'Onjuist coördinatenstelsel',
};

export const describeReason = (code: string) => reasons[code] ?? code;

const events: Record<string, string> = {
  submitted: 'Aangevraagd',
  retried: 'Aangevraagd als herhaling',
  started: 'Gestart door worker',
  'cancellation-requested': 'Annuleringsverzoek geregistreerd',
  cancelled: 'Geannuleerd',
  published: 'Geslaagd en gepubliceerd',
  failed: 'Mislukt',
  interrupted: 'Onderbroken (herstel)',
};

export const describeEvent = (type: string) => events[type] ?? type;
