/**
 * Herbruikbare client voor de NetUnify-API op dezelfde origin.
 * - De sessie is een HttpOnly-cookie van de server; de client bewaart geen authgeheim.
 * - Mutaties krijgen een antiforgerytoken in X-CSRF-TOKEN (opgehaald via /api/v1/auth/csrf).
 * - Fouten worden als ApiError met veilige code en traceId doorgegeven; nooit ruwe tekst.
 */

export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly traceId: string | null;
  readonly retryAfterSeconds: number | null;

  constructor(status: number, code: string, traceId: string | null = null, retryAfterSeconds: number | null = null) {
    super(code);
    this.name = 'ApiError';
    this.status = status;
    this.code = code;
    this.traceId = traceId;
    this.retryAfterSeconds = retryAfterSeconds;
  }
}

export type QueryValue = string | number | readonly number[] | null | undefined;

/** Bouwt een pad met querystring; lege waarden worden weggelaten. */
export function withQuery(path: string, query: Record<string, QueryValue> = {}): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query)) {
    if (value === undefined || value === null || value === '') continue;
    params.append(key, Array.isArray(value) ? value.join(',') : String(value));
  }
  const text = params.toString();
  return text ? `${path}?${text}` : path;
}

/**
 * Leest rel="next" uit een Link-header. Alleen een relatief pad onder /api/v1/ wordt
 * geaccepteerd, zodat een header nooit naar een andere origin kan leiden.
 */
export function parseNextLink(header: string | null): string | null {
  if (!header) return null;
  for (const part of header.split(',')) {
    const match = /^\s*<([^>]*)>\s*;\s*rel="?next"?\s*$/i.exec(part);
    const target = match?.[1];
    if (target && target.startsWith('/api/v1/') && !target.startsWith('//')) return target;
  }
  return null;
}

export interface ResponseWithLink<T> {
  body: T;
  next: string | null;
}

export interface RequestOptions {
  signal?: AbortSignal;
  idempotencyKey?: string;
}

type FetchLike = (input: string, init?: RequestInit) => Promise<Response>;

export class ApiClient {
  private readonly fetchImpl: FetchLike;
  private csrfToken: Promise<string> | null = null;

  constructor(fetchImpl?: FetchLike) {
    this.fetchImpl = fetchImpl ?? ((input, init) => globalThis.fetch(input, init));
  }

  async get<T>(path: string, options: RequestOptions = {}): Promise<T> {
    return (await this.getWithLink<T>(path, options)).body;
  }

  async getWithLink<T>(path: string, options: RequestOptions = {}): Promise<ResponseWithLink<T>> {
    const response = await this.send(path, { method: 'GET' }, options);
    return { body: await readJson<T>(response), next: parseNextLink(response.headers.get('Link')) };
  }

  /** Mutatie met CSRF-token. Bij een verlopen token wordt één keer opnieuw opgehaald. */
  async post<T>(path: string, body: unknown = undefined, options: RequestOptions = {}): Promise<T> {
    for (let attempt = 0; ; attempt++) {
      const headers: Record<string, string> = { 'X-CSRF-TOKEN': await this.csrf(options.signal) };
      if (body !== undefined) headers['Content-Type'] = 'application/json';
      if (options.idempotencyKey) headers['Idempotency-Key'] = options.idempotencyKey;
      try {
        const init: RequestInit = { method: 'POST', headers };
        if (body !== undefined) init.body = JSON.stringify(body);
        return await readJson<T>(await this.send(path, init, options));
      } catch (error) {
        if (attempt === 0 && error instanceof ApiError && error.code === 'CSRF_INVALID') {
          this.resetCsrf();
          continue;
        }
        throw error;
      }
    }
  }

  /** Na aanmelden of afmelden hoort een nieuw token bij de nieuwe identiteit. */
  resetCsrf(): void {
    this.csrfToken = null;
  }

  private csrf(signal?: AbortSignal): Promise<string> {
    if (!this.csrfToken) {
      const options: RequestOptions = signal ? { signal } : {};
      this.csrfToken = this.send('/api/v1/auth/csrf', { method: 'GET' }, options)
        .then((response) => readJson<{ token?: unknown }>(response))
        .then((json) => {
          if (typeof json.token !== 'string' || json.token.length === 0)
            throw new ApiError(200, 'INVALID_RESPONSE');
          return json.token;
        });
      this.csrfToken.catch(() => this.resetCsrf());
    }
    return this.csrfToken;
  }

  private async send(path: string, init: RequestInit, options: RequestOptions): Promise<Response> {
    if (!path.startsWith('/')) throw new ApiError(0, 'INVALID_REQUEST');
    const headers = new Headers(init.headers);
    headers.set('Accept', 'application/json, application/geo+json, application/problem+json');
    const request: RequestInit = { ...init, headers, credentials: 'same-origin', cache: 'no-store' };
    if (options.signal) request.signal = options.signal;
    let response: Response;
    try {
      response = await this.fetchImpl(path, request);
    } catch (error) {
      if (isAbort(error)) throw error;
      throw new ApiError(0, 'NETWORK_ERROR');
    }
    if (!response.ok) throw await toApiError(response);
    return response;
  }
}

function isAbort(error: unknown): boolean {
  return error instanceof DOMException && error.name === 'AbortError';
}

function isJson(response: Response): boolean {
  const type = response.headers.get('Content-Type') ?? '';
  return /^application\/([a-z0-9.+-]*\+)?json\b/i.test(type);
}

async function readJson<T>(response: Response): Promise<T> {
  if (!isJson(response)) throw new ApiError(response.status, 'INVALID_RESPONSE');
  try {
    return (await response.json()) as T;
  } catch {
    throw new ApiError(response.status, 'INVALID_RESPONSE');
  }
}

async function toApiError(response: Response): Promise<ApiError> {
  const retryHeader = response.headers.get('Retry-After');
  const retryAfter = retryHeader && /^\d{1,5}$/.test(retryHeader) ? Number(retryHeader) : null;
  let code = `HTTP_${response.status}`;
  let traceId: string | null = null;
  if (isJson(response)) {
    try {
      const problem = (await response.json()) as { code?: unknown; traceId?: unknown };
      if (typeof problem.code === 'string' && /^[A-Z0-9_]{1,64}$/.test(problem.code)) code = problem.code;
      if (typeof problem.traceId === 'string' && problem.traceId.length <= 128) traceId = problem.traceId;
    } catch {
      // Ongeldige foutinhoud: houd de generieke statuscode aan.
    }
  }
  return new ApiError(response.status, code, traceId, retryAfter);
}
