import { describe, expect, it, vi } from 'vitest';
import { ApiClient, ApiError, parseNextLink, withQuery } from './client';
import { describeError } from './messages';
import { NetUnifyApi } from './netunify';
import { fakeFetch, json, problem } from '../test/fakeApi';

describe('withQuery', () => {
  it('laat lege waarden weg en voegt een bbox samen', () => {
    expect(withQuery('/api/v1/assets', { operator: 'Liander', material: '', jobId: undefined, limit: 50,
      bbox: [5.9, 52, 5.95, 52.05] })).toBe('/api/v1/assets?operator=Liander&limit=50&bbox=5.9%2C52%2C5.95%2C52.05');
    expect(withQuery('/api/v1/jobs')).toBe('/api/v1/jobs');
  });
});

describe('parseNextLink', () => {
  it('accepteert alleen een relatief NetUnify-pad', () => {
    expect(parseNextLink('</api/v1/assets?limit=3&cursor=abc>; rel="next"')).toBe('/api/v1/assets?limit=3&cursor=abc');
    expect(parseNextLink('<https://elders.example/api/v1/x>; rel="next"')).toBeNull();
    expect(parseNextLink('<//elders.example/api/v1/x>; rel="next"')).toBeNull();
    expect(parseNextLink('</api/v1/x>; rel="prev"')).toBeNull();
    expect(parseNextLink(null)).toBeNull();
  });
});

describe('ApiClient', () => {
  it('stuurt cookies alleen naar dezelfde origin en zonder cache', async () => {
    const fetch = fakeFetch({ 'GET /api/v1/sources': () => json({ items: [] }) });
    await new ApiClient(fetch).get('/api/v1/sources');
    const init = fetch.mock.calls[0]![1]!;
    expect(init.credentials).toBe('same-origin');
    expect(init.cache).toBe('no-store');
    expect(new Headers(init.headers).has('X-CSRF-TOKEN')).toBe(false);
  });

  it('vertaalt Problem Details naar een veilige ApiError met traceId', async () => {
    const fetch = fakeFetch({ 'GET /api/v1/jobs': () => problem(401, 'UNAUTHORIZED', 'abc-1') });
    const error = await new ApiClient(fetch).get('/api/v1/jobs').catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({ status: 401, code: 'UNAUTHORIZED', traceId: 'abc-1' });
    expect(describeError(error)).toContain('niet aangemeld');
  });

  it('neemt geen ongeldige foutcode of niet-JSON-inhoud over', async () => {
    const fetch = fakeFetch({
      'GET /a': () => json({ code: 'lowercase <script>', traceId: 1 }, 400),
      'GET /b': () => new Response('<html>stack trace</html>', { status: 500, headers: { 'Content-Type': 'text/html' } }),
    });
    const client = new ApiClient(fetch);
    await expect(client.get('/a')).rejects.toMatchObject({ code: 'HTTP_400', traceId: null });
    await expect(client.get('/b')).rejects.toMatchObject({ code: 'HTTP_500' });
    expect(describeError(await client.get('/b').catch((e: unknown) => e))).toBe('Er ging iets mis op de server.');
  });

  it('meldt netwerkfouten, onverwachte inhoud en geeft annulering door', async () => {
    const client = new ApiClient(vi.fn(async () => { throw new TypeError('Failed to fetch'); }));
    await expect(client.get('/api/v1/sources')).rejects.toMatchObject({ code: 'NETWORK_ERROR', status: 0 });
    const html = new ApiClient(fakeFetch({ 'GET /x': () => new Response('<html/>', { headers: { 'Content-Type': 'text/html' } }) }));
    await expect(html.get('/x')).rejects.toMatchObject({ code: 'INVALID_RESPONSE' });
    const aborting = new ApiClient(vi.fn(async () => { throw new DOMException('gestopt', 'AbortError'); }));
    await expect(aborting.get('/x')).rejects.toMatchObject({ name: 'AbortError' });
    await expect(client.get('relative')).rejects.toMatchObject({ code: 'INVALID_REQUEST' });
  });

  it('haalt het CSRF-token één keer op en stuurt het met idempotencysleutel mee', async () => {
    const fetch = fakeFetch({
      'GET /api/v1/auth/csrf': () => json({ token: 'csrf-1' }),
      'POST /api/v1/jobs': (init) => json({ received: init?.body }, 202),
    });
    const client = new ApiClient(fetch);
    const first = await client.post<{ received: string }>('/api/v1/jobs', { sourceProfile: 'liander-lv-sample' }, { idempotencyKey: 'key-1' });
    await client.post('/api/v1/jobs', undefined, { idempotencyKey: 'key-2' });
    expect(JSON.parse(first.received)).toEqual({ sourceProfile: 'liander-lv-sample' });
    const posts = fetch.mock.calls.filter((call) => call[1]?.method === 'POST');
    expect(fetch.mock.calls.filter((call) => call[0] === '/api/v1/auth/csrf')).toHaveLength(1);
    const headers = new Headers(posts[0]![1]!.headers);
    expect(headers.get('X-CSRF-TOKEN')).toBe('csrf-1');
    expect(headers.get('Idempotency-Key')).toBe('key-1');
    expect(headers.get('Content-Type')).toBe('application/json');
    expect(new Headers(posts[1]![1]!.headers).has('Content-Type')).toBe(false);
  });

  it('vernieuwt een afgekeurd CSRF-token precies één keer', async () => {
    let tokens = 0;
    const fetch = fakeFetch({
      'GET /api/v1/auth/csrf': () => json({ token: `csrf-${++tokens}` }),
      'POST /api/v1/jobs/1/cancel': (init) => new Headers(init?.headers).get('X-CSRF-TOKEN') === 'csrf-2'
        ? json({ status: 'cancelled' }, 202) : problem(400, 'CSRF_INVALID'),
      'POST /api/v1/jobs/2/cancel': () => problem(400, 'CSRF_INVALID'),
    });
    const client = new ApiClient(fetch);
    await expect(client.post('/api/v1/jobs/1/cancel')).resolves.toEqual({ status: 'cancelled' });
    await expect(client.post('/api/v1/jobs/2/cancel')).rejects.toMatchObject({ code: 'CSRF_INVALID' });
    expect(tokens).toBe(3);
  });

  it('leest Retry-After bij een volle wachtrij', async () => {
    const fetch = fakeFetch({
      'GET /api/v1/auth/csrf': () => json({ token: 't' }),
      'POST /api/v1/jobs': () => json({ code: 'QUEUE_FULL', traceId: 'q' }, 429, { 'Retry-After': '10' }),
    });
    const error = await new ApiClient(fetch).post('/api/v1/jobs', {}).catch((e: unknown) => e);
    expect(error).toMatchObject({ status: 429, code: 'QUEUE_FULL', retryAfterSeconds: 10 });
    expect(describeError(error)).toContain('10 seconden');
  });

  it('geeft de next-link van een assetpagina terug', async () => {
    const fetch = fakeFetch({
      'GET /api/v1/assets': () => new Response(JSON.stringify({ type: 'FeatureCollection', features: [] }), {
        headers: { 'Content-Type': 'application/geo+json', Link: '</api/v1/assets?limit=2&cursor=c1>; rel="next"' },
      }),
    });
    const api = new NetUnifyApi(new ApiClient(fetch));
    const page = await api.assets({ operator: 'Liander' }, 2);
    expect(fetch.mock.calls[0]![0]).toBe('/api/v1/assets?operator=Liander&limit=2');
    expect(page.next).toBe('/api/v1/assets?limit=2&cursor=c1');
  });
});
