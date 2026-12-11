import { ApiError } from './client';

/** Veilige Nederlandse uitleg bij een API-fout. Toont nooit ruwe exceptie- of brontekst. */
export function describeError(error: unknown): string {
  if (!(error instanceof ApiError)) return 'Er ging iets onverwachts mis in de browser.';
  switch (error.code) {
    case 'NETWORK_ERROR': return 'De NetUnify-server is niet bereikbaar. Controleer of de API draait.';
    case 'UNAUTHORIZED': return 'U bent niet aangemeld. Meld u aan om gegevens te bekijken.';
    case 'FORBIDDEN': return 'Uw rol heeft geen toegang tot deze actie of gegevens.';
    case 'CSRF_INVALID': return 'De beveiligingscontrole is verlopen. Probeer het opnieuw.';
    case 'INVALID_CREDENTIALS':
      return 'Aanmelden is niet gelukt. Controleer gebruikersnaam en wachtwoord. Na herhaalde mislukte pogingen wordt het account tijdelijk geblokkeerd.';
    case 'TOO_MANY_ATTEMPTS':
      return `Te veel aanmeldpogingen vanaf dit adres. Probeer het over ${error.retryAfterSeconds ?? 60} seconden opnieuw.`;
    case 'INVALID_BBOX': return 'Het kaartgebied is ongeldig, te groot of ligt buiten Nederland.';
    case 'AREA_TOO_LARGE': return 'Het gebied is groter dan 25 km². Zoom verder in en probeer het opnieuw.';
    case 'AREA_REQUIRED': return 'Dit bronprofiel heeft een gebied nodig. Start de import vanaf de kaart.';
    case 'AREA_NOT_ALLOWED': return 'Dit vaste bronprofiel accepteert geen eigen gebied.';
    case 'INVALID_CURSOR': return 'De paginering is verlopen of gewijzigd. Laad de lijst opnieuw.';
    case 'QUEUE_FULL':
      return `De wachtrij is vol. Probeer het over ${error.retryAfterSeconds ?? 10} seconden opnieuw.`;
    case 'IDEMPOTENCY_CONFLICT': return 'Deze aanvraag botst met een eerdere aanvraag. Start een nieuwe aanvraag.';
    case 'CANCEL_TOO_LATE': return 'De job is al afgerond; annuleren is niet meer mogelijk.';
    case 'INVALID_JOB_STATE': return 'Deze actie is in de huidige jobstatus niet toegestaan.';
    case 'RESULT_NOT_AVAILABLE': return 'Er is (nog) geen resultaat beschikbaar voor deze job.';
    case 'JOB_NOT_FOUND': return 'Deze job bestaat niet.';
    case 'SOURCE_UNAVAILABLE': return 'Dit bronprofiel is niet beschikbaar.';
    case 'MAPPING_VERSION_UNSUPPORTED': return 'De mappingversie is verouderd. Vernieuw de broncatalogus.';
    case 'STORAGE_UNAVAILABLE': return 'De opslag is tijdelijk niet beschikbaar.';
    case 'INVALID_RESPONSE': return 'De server gaf een onverwacht antwoord.';
    default:
      if (error.status === 404) return 'Niet gevonden.';
      if (error.status >= 500) return 'Er ging iets mis op de server.';
      return 'De aanvraag kon niet worden uitgevoerd.';
  }
}
