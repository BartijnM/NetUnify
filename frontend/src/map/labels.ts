// Nederlandse uitleg bij de verklaringscodes van GET /insights (B05). Een onbekende code blijft zichtbaar als code.

const nullReasons: Record<string, string> = {
  NOT_MEASURED: 'niet gemeten',
  ZERO_DENOMINATOR: 'n.v.t.: de noemer is nul',
  NO_SNAPSHOT: 'n.v.t.: geen gepubliceerde import gekozen',
  NO_ANALYSIS_AREA: 'n.v.t.: deze bron is zonder gebied geselecteerd (eerste actieve records)',
  AREA_OUTSIDE_SOURCE_SELECTION: 'n.v.t.: het gekozen gebied valt buiten de importselectie van deze bron',
  MULTIPLE_SOURCE_AREAS: 'n.v.t.: meerdere bronnen met verschillende gebieden; geen gezamenlijke dichtheid',
};

export function describeNullReason(code: string | null): string {
  if (code === null) return 'onbekend';
  return nullReasons[code] ?? `onbekend (${code})`;
}

/** Veldnotitie: een null-reden of een algemene toelichting. */
export function describeFieldNote(code: string): string {
  return nullReasons[code] ?? describeNote(code);
}

const notes: Record<string, string> = {
  NO_PUBLISHED_SNAPSHOT: 'Er is voor deze filters nog geen geslaagde import gepubliceerd.',
  SELECTIONS_NOT_COMPARABLE:
    'De gekozen bronnen hebben verschillende gebieden en spanningsniveaus (LS tegenover MS). Vergelijk ze niet als volledige netten.',
  IMPORT_QUALITY_COVERS_FULL_IMPORT:
    'Importkwaliteit geldt voor de volledige import, niet voor het gekozen gebied of materiaal.',
  MATERIAL_FILTER_EXCLUDES_UNKNOWN: 'Het materiaalfilter laat assets met onbekend materiaal weg.',
  SELECTIONS_MAY_OVERLAP:
    'Voor een bron zijn meerdere imports gepubliceerd (vaste selectie en gekozen gebieden). Die kunnen overlappen; een lijn kan dan dubbel meetellen.',
};

export function describeNote(code: string): string {
  return notes[code] ?? `Opmerking van de server: ${code}`;
}

const fields: Record<string, string> = {
  read: 'Gelezen records',
  accepted: 'Geaccepteerd',
  quarantined: 'Quarantaine',
  acceptedPercent: 'Aandeel geaccepteerd',
  quarantinedPercent: 'Aandeel quarantaine',
  sourceIdsPresent: 'Records met bron-ID',
  sourceIdsPresentPercent: 'Aandeel met bron-ID',
  extraDuplicateOccurrences: 'Extra duplicaatvoorkomens',
  duplicateRejectedRecords: 'Afgekeurd wegens duplicaat',
  geometriesUsable: 'Bruikbare geometrieën',
  geometriesUsablePercent: 'Aandeel bruikbare geometrie',
  knownVoltageKvPercent: 'Bekende exacte spanning',
  knownMaterialPercent: 'Bekend materiaal',
  percent: 'Percentages',
  materials: 'Materiaalmix',
};

export function describeField(field: string): string {
  return fields[field] ?? field;
}

export const areaKinds: Record<string, string> = {
  sourceSelection: 'vaste importselectie van de bron',
  sourceSelectionWithinRequestBbox: 'deel van de importselectie binnen het gekozen gebied',
};
