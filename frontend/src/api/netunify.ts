import { ApiClient, withQuery, type RequestOptions, type ResponseWithLink } from './client';
import type {
  AssetFeatureCollection, AssetFilters, Insights, JobDetailDto, JobDto, JobStatus, Page,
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

  sources(options?: RequestOptions): Promise<SourceCatalog> {
    return this.client.get('/api/v1/sources', options);
  }

  jobs(query: { limit?: number; cursor?: string; operator?: string; status?: JobStatus } = {},
    options?: RequestOptions): Promise<Page<JobDto>> {
    return this.client.get(withQuery('/api/v1/jobs', query), options);
  }

  job(jobId: string, options?: RequestOptions): Promise<JobDetailDto> {
    return this.client.get(`/api/v1/jobs/${encodeURIComponent(jobId)}`, options);
  }

  /** Eerste assetpagina; vervolgpagina's via de geretourneerde next-link. */
  assets(filters: AssetFilters = {}, limit?: number,
    options?: RequestOptions): Promise<ResponseWithLink<AssetFeatureCollection>> {
    return this.client.getWithLink(withQuery('/api/v1/assets', { ...filters, limit }), options);
  }

  assetsNext(next: string, options?: RequestOptions): Promise<ResponseWithLink<AssetFeatureCollection>> {
    return this.client.getWithLink(next, options);
  }

  insights(filters: AssetFilters = {}, options?: RequestOptions): Promise<Insights> {
    return this.client.get(withQuery('/api/v1/insights', { ...filters }), options);
  }
}

/** Nieuwe sleutel per bedoelde aanvraag; hergebruik hem bij een netwerkherhaling. */
export function newIdempotencyKey(): string {
  return crypto.randomUUID();
}
