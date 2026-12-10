import { Component, lazy, Suspense, type ReactNode } from 'react';
import type { MapViewProps } from './model';

// De ArcGIS-bundel is groot en wordt pas geladen als de kaartpagina opent.
const ArcGisMap = lazy(() => import('./ArcGisMap'));

/** Vangt een kaart die niet kan laden (bundel, WebGL); filters, tabel en inzichten blijven werken. */
class MapBoundary extends Component<{ children: ReactNode }, { failed: boolean }> {
  override state = { failed: false };

  static getDerivedStateFromError() {
    return { failed: true };
  }

  override render() {
    if (this.state.failed) {
      return (
        <div className="map-canvas map-failed" role="alert">
          <p>
            De kaart kan in deze browser niet worden geladen (bijvoorbeeld zonder WebGL2).
            De tabel met assets en de inzichten hieronder blijven beschikbaar.
          </p>
        </div>
      );
    }
    return this.props.children;
  }
}

export function MapPanel(props: MapViewProps) {
  return (
    <MapBoundary>
      <Suspense fallback={<div className="map-canvas map-loading" role="status">Kaart laden…</div>}>
        <ArcGisMap {...props} />
      </Suspense>
    </MapBoundary>
  );
}
