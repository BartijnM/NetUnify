import { useEffect, useRef, useState } from 'react';
import type { DownloadedFile } from '../api/client';
import type { JobDetailDto } from '../api/types';
import { ErrorMessage } from '../components/Status';
import { useSession } from '../session/SessionContext';
import { isActive } from './labels';

/** Bewaart een opgehaald bestand via een tijdelijke object-URL. Tests vervangen save(). */
export const fileSaver = {
  save(file: DownloadedFile): void {
    const url = URL.createObjectURL(file.blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = file.fileName;
    link.rel = 'noopener';
    document.body.append(link);
    link.click();
    link.remove();
    // Even wachten zodat de browser de download kan starten voordat de URL vervalt.
    setTimeout(() => URL.revokeObjectURL(url), 30_000);
  },
};

type ExportState =
  | { kind: 'idle' }
  | { kind: 'busy' }
  | { kind: 'done'; fileName: string }
  | { kind: 'error'; error: unknown };

/**
 * Downloadknop die eerst via de API ophaalt: zo verschijnen 401/403/409 en netwerkfouten als melding
 * op de pagina. Een niet-beschikbare export is uitgeschakeld mét uitleg, niet verborgen.
 */
export function ExportButton({ label, load, unavailableReason }: {
  label: string;
  load: (signal: AbortSignal) => Promise<DownloadedFile>;
  /** null = beschikbaar. */
  unavailableReason: string | null;
}) {
  const [state, setState] = useState<ExportState>({ kind: 'idle' });
  const abort = useRef<AbortController | null>(null);
  useEffect(() => () => abort.current?.abort(), []);

  const start = async () => {
    if (abort.current) return; // al bezig: geen tweede verzoek bij dubbel klikken
    const controller = new AbortController();
    abort.current = controller;
    setState({ kind: 'busy' });
    try {
      const file = await load(controller.signal);
      fileSaver.save(file);
      setState({ kind: 'done', fileName: file.fileName });
    } catch (error) {
      if (!controller.signal.aborted) setState({ kind: 'error', error });
    } finally {
      if (abort.current === controller) abort.current = null;
    }
  };

  const disabled = unavailableReason !== null || state.kind === 'busy';
  return (
    <div className="export">
      <button type="button" className="secondary" onClick={() => void start()} disabled={disabled}>
        {state.kind === 'busy' ? 'Bezig met ophalen…' : label}
      </button>
      {unavailableReason && <p className="muted small">{unavailableReason}</p>}
      {state.kind === 'done' && <p className="muted small" role="status">Download gestart: <code>{state.fileName}</code></p>}
      {state.kind === 'error' && <ErrorMessage error={state.error} />}
    </div>
  );
}

/** Exports van één poging, met de serverregels als beschikbaarheid. */
export function JobExports({ job }: { job: JobDetailDto }) {
  const { api } = useSession();
  const assetsReason = job.status === 'succeeded' && job.resultAvailable
    ? null
    : isActive(job.status)
      ? 'Beschikbaar zodra deze poging is geslaagd.'
      : 'Deze poging heeft geen gepubliceerd resultaat. Een eerdere geslaagde publicatie blijft geldig.';
  const errorsReason = isActive(job.status) ? 'Beschikbaar zodra deze poging is afgerond.' : null;
  return (
    <section aria-labelledby="exports-title" className="export-section">
      <h2 id="exports-title">Exports</h2>
      <div className="exports">
        <div>
          <h3>Assets (GeoJSON)</h3>
          <p className="muted small">Alle geaccepteerde lijnen van deze poging, volledig en in WGS84, met herkomst per lijn.</p>
          <ExportButton label="Download GeoJSON" unavailableReason={assetsReason}
            load={(signal) => api.exportAssets(job.jobId, { signal })} />
        </div>
        <div>
          <h3>Quarantaine (CSV)</h3>
          <p className="muted small">
            Afgekeurde records met recordnummer, bron-ID en reden. Zonder records bevat het bestand alleen de kopregel.
            {(job.status === 'failed' || job.status === 'cancelled')
              && ' Bij een niet-geslaagde poging is dit geen definitieve controle van de bron.'}
          </p>
          <ExportButton label="Download CSV" unavailableReason={errorsReason}
            load={(signal) => api.exportErrors(job.jobId, { signal })} />
        </div>
      </div>
    </section>
  );
}
