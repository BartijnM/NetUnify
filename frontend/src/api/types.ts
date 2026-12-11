// DTO's volgens docs/api-contract.md. Onbekend blijft null; nooit als nul interpreteren.

export type Role = 'Analyst' | 'Admin';
export type JobStatus = 'queued' | 'running' | 'succeeded' | 'failed' | 'cancelled';

export interface Page<T> {
  items: T[];
  nextCursor: string | null;
}

export interface JobCounts {
  read: number;
  accepted: number;
  quarantined: number;
}

export interface JobDto {
  jobId: string;
  operator: string;
  dataset: string;
  status: JobStatus;
  submittedAt: string;
  counts: JobCounts | null;
}

export interface SourceSelection {
  kind: 'bbox' | 'firstActiveRecords' | 'area' | string;
  crs: string;
  bbox?: number[] | null;
  /** Alleen bij kind 'area': het sjabloon van een gebiedsprofiel (B06). */
  maxAreaKm2?: number;
  maxRecords?: number;
  limit?: number;
}

export interface JobDetailDto extends JobDto {
  sourceProfile: string;
  discipline: string;
  selection: SourceSelection;
  mappingVersion: string;
  startedAt: string | null;
  finishedAt: string | null;
  retryOf: string | null;
  cancelRequested: boolean;
  countsAreFinal: boolean;
  errorCode: string | null;
  resultAvailable: boolean;
}

export interface JobErrorItem {
  recordNumber: number;
  sourceRecordId: string | null;
  reasonCode: string;
}

export interface JobAuditItem {
  eventId: string;
  at: string;
  eventType: string;
  actorId: string;
  fromStatus: JobStatus | null;
  toStatus: JobStatus;
  errorCode: string | null;
  traceId: string | null;
}

export interface CancelResult {
  jobId: string;
  status: JobStatus;
  cancelRequested: boolean;
}

export interface SourceItem {
  sourceProfile: string;
  operator: string;
  dataset: string;
  discipline: string;
  mappingVersion: string;
  selection: SourceSelection;
  preservesFullGeometry: boolean;
  /** Gebiedsprofiel: de Admin kiest het gebied op de kaart (B06). */
  areaSelection?: boolean;
  areaLimits?: { maxAreaKm2: number; maxRecords: number } | null;
  available: boolean;
  unavailableReason: string | null;
  attribution: { name: string; url: string };
}

export interface SourceCatalog {
  items: SourceItem[];
}

export interface SessionUser {
  userName: string;
  role: Role;
}

export interface SnapshotInfo {
  snapshotId: string;
  jobId: string;
  sourceProfile: string;
  operator: string;
  voltageClass: string;
  mappingVersion: string;
  sourceDataset: string;
  selection: SourceSelection;
  retrievedAt: string;
  sourceDate: string | null;
  publishedAt: string;
  current: boolean;
}

export interface AssetFilters {
  operator?: string;
  voltageClass?: string;
  material?: string;
  /** WGS84: west,zuid,oost,noord. */
  bbox?: [number, number, number, number];
  jobId?: string;
}

export interface AssetProperties {
  jobId: string;
  sourceRecordId: string;
  operator: string;
  sourceDataset: string;
  mappingVersion: string;
  discipline: string;
  assetType: string;
  voltageClass: string;
  voltageKv: number | null;
  material: string | null;
}

export interface AssetFeature {
  type: 'Feature';
  id: string;
  properties: AssetProperties;
  geometry: { type: 'MultiLineString'; coordinates: number[][][] };
}

export interface AssetFeatureCollection {
  type: 'FeatureCollection';
  metadata: {
    crs: string;
    geometry: string;
    bboxMode: string | null;
    limit: number;
    returned: number;
    nextCursor: string | null;
    filters: unknown;
    snapshots: SnapshotInfo[];
  };
  features: AssetFeature[];
}

export interface InsightNote {
  field: string;
  code: string;
}

export interface CountItem {
  value: string | null;
  count: number;
  percent: number | null;
}

export interface ImportQuality {
  snapshotId: string;
  jobId: string;
  sourceProfile: string;
  operator: string;
  read: number | null;
  accepted: number | null;
  quarantined: number | null;
  acceptedPercent: number | null;
  quarantinedPercent: number | null;
  quarantineReasons: { reasonCode: string; count: number }[];
  sourceIdsPresent: number | null;
  sourceIdsPresentPercent: number | null;
  extraDuplicateOccurrences: number | null;
  duplicateRejectedRecords: number | null;
  geometriesUsable: number | null;
  geometriesUsablePercent: number | null;
  knownVoltageKv: number;
  knownVoltageKvPercent: number | null;
  knownMaterial: number;
  knownMaterialPercent: number | null;
  notes: InsightNote[];
}

export interface DensityValue {
  snapshotId: string | null;
  sourceProfile: string | null;
  clippedLengthMeters: number | null;
  areaKm2: number | null;
  metersPerKm2: number | null;
  area: { kind: string; crs: string; sourceBbox: number[]; requestBbox: number[] | null } | null;
  nullReason: string | null;
}

export interface Insights {
  filters: unknown;
  snapshots: SnapshotInfo[];
  importQuality: ImportQuality[];
  selection: {
    assetCount: number;
    fullGeometryLengthMeters: number;
    operators: CountItem[];
    voltageClasses: CountItem[];
    voltageKv: { voltageKv: number | null; count: number; percent: number | null }[];
    materials: CountItem[];
    notes: InsightNote[];
  };
  density: { combined: DensityValue; bySource: DensityValue[] };
  notes: string[];
}
