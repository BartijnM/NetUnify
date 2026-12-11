import { ApiClient, withQuery, type DownloadedFile, type RequestOptions, type ResponseWithLink } from './client';
import type {
  AssetFeatureCollection, AssetFilters, CancelResult, Insights, JobAuditItem, JobDetailDto, JobDto,
  JobErrorItem, JobStatus, Page,
  SessionUser, SourceCatalog,
} from './types';

/** Getypeerde endpoints bovenop ApiClient. Alleen paden van de NetUnify-API zelf. */
export class NetUnifyApi {
  readonly client: ApiClient;

  constructor(client: ApiClient = new ApiClient()) {
    this.client = client;
  }

  me(options?: RequestOptions): Promise<SessionUser> {
    return this.client.get('/api/v1/auth/me', options);
  }

  /**
   * Meldt aan met een lokaal account. Het CSRF-token hoort bij de identiteit: daarom wordt het
   * na aanmelden vergeten en bij de volgende mutatie opnieuw opgehaald.
   */
  async login(userName: string, password: string, options?: RequestOptions): Promise<SessionUser> {
    try {
      return await this.client.post<SessionUser>('/api/v1/auth/login', { userName, password }, options);
    } finally {
      this.client.resetCsrf();
    }
  }

  /** Beëindigt de sessie op de server (alle sessies van dit account). */
  async logout(options?: RequestOptions): Promise<void> {
    try {
      await this.client.post<void>('/api/v1/auth/logout', undefined, options);
    } finally {
      this.client.resetCsrf();
    }
  }

  sources(options?: RequestOptions): Promise<SourceCatalog> {
    return this.client.get('/api/v1/sources', options);
  }

  jobs(query: { limit?: number; cursor?: string; operator?: string; status?: JobStatus } = {},
    options?: RequestOptions): Promise<Page<JobDto>> {
    return this.client.get(withQuery('/api/v1/jobs', query), options);
  }

  job(jobId: string, options?: RequestOptions): Promise<JobDetailDto> {
    return this.client.get(jobPath(jobId), options);
  }

  /** Start een import. De sleutel hoort bij één bedoelde aanvraag en wordt bij herhaling hergebruikt. */
  /** bbox (WGS84 west, zuid, oost, noord) alleen bij een gebiedsprofiel. */
  createJob(sourceProfile: string, mappingVersion: string, idempotencyKey: string,
    options?: RequestOptions & { bbox?: readonly number[] }): Promise<JobDetailDto> {
    const { bbox, ...rest } = options ?? {};
    const body = bbox ? { sourceProfile, mappingVersion, bbox: [...bbox] } : { sourceProfile, mappingVersion };
    return this.client.post('/api/v1/jobs', body, { ...rest, idempotencyKey });
  }

  cancelJob(jobId: string, options?: RequestOptions): Promise<CancelResult> {
    return this.client.post(`${jobPath(jobId)}/cancel`, undefined, options);
  }

  retryJob(jobId: string, idempotencyKey: string, options?: RequestOptions): Promise<JobDetailDto> {
    return this.client.post(`${jobPath(jobId)}/retry`, undefined, { ...options, idempotencyKey });
  }

  jobErrors(jobId: string, cursor?: string, options?: RequestOptions): Promise<Page<JobErrorItem>> {
    return this.client.get(withQuery(`${jobPath(jobId)}/errors`, { limit: 50, cursor }), options);
  }

  jobAudit(jobId: string, cursor?: string, options?: RequestOptions): Promise<Page<JobAuditItem>> {
    return this.client.get(withQuery(`${jobPath(jobId)}/audit`, { limit: 50, cursor }), options);
  }

  /** GeoJSON met alle geaccepteerde lijnen van één geslaagde poging (volledige import, geen filters). */
  exportAssets(jobId: string, options?: RequestOptions): Promise<DownloadedFile> {
    return this.client.download(`${jobPath(jobId)}/exports/assets`, 'json', `netunify-${jobId}.geojson`, options);
  }

  /** CSV met de quarantaine van een afgesloten poging; zonder records alleen de kopregel. */
  exportErrors(jobId: string, options?: RequestOptions): Promise<DownloadedFile> {
    return this.client.download(`${jobPath(jobId)}/exports/errors`, 'csv', `netunify-${jobId}-errors.csv`, options);
  }

  /** Eerste assetpagina; vervolgpagina's via de geretourneerde next-link. */
  assets(filters: AssetFilters = {}, limit?: number,
    options?: RequestOptions): Promise<ResponseWithLink<AssetFeatureCollection>> {
    return this.client.getWithLink(withQuery('/api/v1/assets', { ...readFilters(filters), limit }), options);
  }

  assetsNext(next: string, options?: RequestOptions): Promise<ResponseWithLink<AssetFeatureCollection>> {
    return this.client.getWithLink(next, options);
  }

  insights(filters: AssetFilters = {}, options?: RequestOptions): Promise<Insights> {
    return this.client.get(withQuery('/api/v1/insights', readFilters(filters)), options);
  }
}

/** Leesfilters als querywaarden in vaste volgorde; de bbox altijd met zes decimalen en nooit met exponent. */
function readFilters(filters: AssetFilters) {
  return {
    operator: filters.operator,
    voltageClass: filters.voltageClass,
    material: filters.material,
    bbox: filters.bbox?.map((v) => v.toFixed(6)).join(','),
    jobId: filters.jobId,
  };
}

function jobPath(jobId: string): string {
  return `/api/v1/jobs/${encodeURIComponent(jobId)}`;
}

/** Nieuwe sleutel per bedoelde aanvraag; hergebruik hem bij een netwerkherhaling. */
export function newIdempotencyKey(): string {
  return crypto.randomUUID();
}
