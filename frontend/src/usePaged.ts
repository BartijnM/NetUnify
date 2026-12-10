import { useCallback, useEffect, useRef, useState } from 'react';
import type { Page } from './api/types';

export interface PagedState<T> {
  items: T[];
  nextCursor: string | null;
  status: 'loading' | 'ready' | 'error';
  loadingMore: boolean;
  error: unknown;
  pages: number;
}

/**
 * Keysetpaginering met cursor. Bij gewijzigde deps begint de lijst opnieuw; de cursor hoort
 * bij de filters waarmee hij is opgehaald. refresh() herlaadt alleen de eerste pagina.
 */
export function usePaged<T>(load: (cursor: string | undefined, signal: AbortSignal) => Promise<Page<T>>,
  deps: readonly unknown[]) {
  const [state, setState] = useState<PagedState<T>>({
    items: [], nextCursor: null, status: 'loading', loadingMore: false, error: null, pages: 0,
  });
  const [version, setVersion] = useState(0);
  const loadRef = useRef(load);
  loadRef.current = load;
  const abortMore = useRef<AbortController | null>(null);
  const quiet = useRef(false);

  useEffect(() => {
    const abort = new AbortController();
    abortMore.current?.abort();
    if (!quiet.current) setState((s) => ({ ...s, status: 'loading', error: null }));
    quiet.current = false;
    loadRef.current(undefined, abort.signal).then(
      (page) => {
        if (!abort.signal.aborted)
          setState({ items: page.items, nextCursor: page.nextCursor, status: 'ready', loadingMore: false, error: null, pages: 1 });
      },
      (error: unknown) => {
        if (!abort.signal.aborted) setState((s) => ({ ...s, status: 'error', error, loadingMore: false }));
      });
    return () => abort.abort();
  }, [...deps, version]);

  const refresh = useCallback((silently = false) => {
    quiet.current = silently;
    setVersion((v) => v + 1);
  }, []);

  const stateRef = useRef(state);
  stateRef.current = state;

  const loadMore = useCallback(() => {
    const current = stateRef.current;
    if (!current.nextCursor || current.loadingMore || abortMore.current?.signal.aborted === false) return;
    const cursor = current.nextCursor;
    const abort = new AbortController();
    abortMore.current = abort;
    setState((s) => ({ ...s, loadingMore: true, error: null }));
    loadRef.current(cursor, abort.signal).then(
      (page) => {
        if (abort.signal.aborted) return;
        abortMore.current = null;
        setState((s) => ({ ...s, items: [...s.items, ...page.items], nextCursor: page.nextCursor,
          loadingMore: false, error: null, pages: s.pages + 1 }));
      },
      (error: unknown) => {
        if (abort.signal.aborted) return;
        abortMore.current = null;
        setState((s) => ({ ...s, loadingMore: false, error }));
      });
  }, []);

  useEffect(() => () => abortMore.current?.abort(), []);

  return { state, refresh, loadMore };
}
