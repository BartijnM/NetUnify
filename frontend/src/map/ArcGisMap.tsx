import '@arcgis/core/assets/esri/themes/light/main.css';
import esriConfig from '@arcgis/core/config.js';
import * as reactiveUtils from '@arcgis/core/core/reactiveUtils.js';
import Graphic from '@arcgis/core/Graphic.js';
import Extent from '@arcgis/core/geometry/Extent.js';
import Point from '@arcgis/core/geometry/Point.js';
import Polygon from '@arcgis/core/geometry/Polygon.js';
import Polyline from '@arcgis/core/geometry/Polyline.js';
import * as webMercatorUtils from '@arcgis/core/geometry/support/webMercatorUtils.js';
import FeatureLayer from '@arcgis/core/layers/FeatureLayer.js';
import GraphicsLayer from '@arcgis/core/layers/GraphicsLayer.js';
import WebTileLayer from '@arcgis/core/layers/WebTileLayer.js';
import type { PopupTemplateProperties } from '@arcgis/core/PopupTemplate.js';
import MapView from '@arcgis/core/views/MapView.js';
import { useEffect, useRef, useState } from 'react';
import type { AssetFeature } from '../api/types';
import { featureExtent, layerStyle, OPERATORS, voltageClassLabels, type Bbox, type MapViewProps, type Operator } from './model';

// Assets (workers, vertalingen) komen van dezelfde origin; zie vite.config.ts. Geen Esri-CDN,
// geen API-sleutel en geen betaalde Esri-diensten.
esriConfig.assetsPath = '/arcgis-assets';

const WGS84 = { wkid: 4326 };
const NETHERLANDS = { center: [5.3, 52.2] as [number, number], zoom: 7 };
// Tegelgebruiksbeleid OSM: de officiële HTTPS-URL zonder subdomeinen, zichtbare attributie.
const OSM_TILES = 'https://tile.openstreetmap.org/{level}/{col}/{row}.png';
const OSM_PROBE = 'https://tile.openstreetmap.org/7/65/42.png';
const OSM_COPYRIGHT = '© OpenStreetMap-bijdragers';

const fields = [
  { name: 'oid', type: 'oid' as const },
  { name: 'assetId', type: 'string' as const },
  { name: 'sourceRecordId', type: 'string' as const },
  { name: 'operator', type: 'string' as const },
  { name: 'sourceDataset', type: 'string' as const },
  { name: 'mappingVersion', type: 'string' as const },
  { name: 'jobId', type: 'string' as const },
  { name: 'assetType', type: 'string' as const },
  { name: 'voltageClass', type: 'string' as const },
  { name: 'voltageKv', type: 'string' as const },
  { name: 'material', type: 'string' as const },
];

/** Popupinhoud via DOM-tekst, nooit als HTML uit brondata. Onbekend blijft zichtbaar onbekend. */
function popupContent(attributes: Record<string, string>): HTMLElement {
  const root = document.createElement('div');
  const list = document.createElement('dl');
  list.className = 'popup-facts';
  const rows: [string, string | undefined][] = [
    ['Bronrecord', attributes.sourceRecordId],
    ['Netbeheerder', attributes.operator],
    ['Brondataset', attributes.sourceDataset],
    ['Type', attributes.assetType],
    ['Spanningsklasse', attributes.voltageClass],
    ['Spanning (kV)', attributes.voltageKv],
    ['Materiaal', attributes.material],
    ['Mappingversie', attributes.mappingVersion],
    ['Importjob', attributes.jobId],
  ];
  for (const [label, value] of rows) {
    const dt = document.createElement('dt');
    dt.textContent = label;
    const dd = document.createElement('dd');
    dd.textContent = value ?? 'onbekend';
    list.append(dt, dd);
  }
  const note = document.createElement('p');
  note.textContent = 'Ligging uit open data. Geen KLIC en geen informatie voor graafveiligheid.';
  root.append(list, note);
  return root;
}

// Autocast-objecten in plaats van klasse-instanties: de ArcGIS-typen accepteren die ook met exactOptionalPropertyTypes.
const popupTemplate: PopupTemplateProperties = {
  title: '{operator} · bronrecord {sourceRecordId}',
  content: (event: { graphic: Graphic }) => popupContent(event.graphic.attributes as Record<string, string>),
};

function toGraphic(feature: AssetFeature, oid: number): Graphic {
  const p = feature.properties;
  return new Graphic({
    geometry: new Polyline({ paths: feature.geometry.coordinates, spatialReference: WGS84 }),
    attributes: {
      oid,
      assetId: feature.id,
      sourceRecordId: p.sourceRecordId,
      operator: p.operator,
      sourceDataset: p.sourceDataset,
      mappingVersion: p.mappingVersion,
      jobId: p.jobId,
      assetType: p.assetType,
      voltageClass: voltageClassLabels[p.voltageClass] ?? p.voltageClass,
      voltageKv: p.voltageKv === null ? 'onbekend' : String(p.voltageKv).replace('.', ','),
      material: p.material ?? 'onbekend',
    },
  });
}

function sourceLayer(operator: Operator, graphics: Graphic[]): FeatureLayer {
  const style = layerStyle[operator];
  return new FeatureLayer({
    id: `source-${operator}`,
    title: operator,
    source: graphics,
    objectIdField: 'oid',
    fields,
    geometryType: 'polyline',
    spatialReference: WGS84,
    outFields: ['*'],
    popupTemplate,
    renderer: {
      type: 'simple',
      symbol: { type: 'simple-line', color: style.color, width: 3, style: style.dash === 'dash' ? 'dash' : style.dash === 'dot' ? 'short-dot' : 'solid' },
    },
  });
}

// Vorm verschilt per bron, zodat kleur niet het enige onderscheid is.
const markerShapes: Record<Operator, 'circle' | 'square' | 'diamond'> = { Liander: 'circle', Enexis: 'square', Stedin: 'diamond' };

/**
 * De bronselecties zijn ca. 200 × 200 m en liggen ver uit elkaar; uitgezoomd zijn de lijnen onzichtbaar.
 * Eén marker per bron op het midden van zijn lijnen maakt ze vindbaar; ingezoomd verdwijnt hij.
 */
function markerLayer(operator: Operator, features: AssetFeature[]): GraphicsLayer {
  const layer = new GraphicsLayer({ id: `marker-${operator}`, title: `${operator} (overzicht)`, maxScale: 60000, listMode: 'hide' });
  const extent = featureExtent(features);
  if (!extent) return layer;
  const count = features.length;
  layer.add(new Graphic({
    geometry: new Point({ x: (extent[0] + extent[2]) / 2, y: (extent[1] + extent[3]) / 2, spatialReference: WGS84 }),
    attributes: { operator, count },
    symbol: { type: 'simple-marker', style: markerShapes[operator], color: layerStyle[operator].color, size: 14, outline: { color: 'white', width: 2 } },
    popupTemplate: {
      title: operator,
      content: () => {
        const p = document.createElement('p');
        p.textContent = `${count} ${count === 1 ? 'asset' : 'assets'} in deze selectie. Zoom in om de lijnen te zien.`;
        return p;
      },
    },
  }));
  return layer;
}

function applyVisibility(mapView: MapView, visible: Record<Operator, boolean>) {
  for (const operator of OPERATORS) {
    for (const id of [`source-${operator}`, `marker-${operator}`]) {
      const layer = mapView.map?.findLayerById(id);
      if (layer) layer.visible = visible[operator];
    }
  }
}

function toExtent(bbox: Bbox): Extent {
  return new Extent({ xmin: bbox[0], ymin: bbox[1], xmax: bbox[2], ymax: bbox[3], spatialReference: WGS84 });
}

export default function ArcGisMap(props: MapViewProps) {
  const container = useRef<HTMLDivElement>(null);
  const view = useRef<MapView | null>(null);
  const graphics = useRef<Map<string, Graphic>>(new Map());
  const callbacks = useRef(props);
  callbacks.current = props;
  // De view kan weigeren te starten (geen WebGL2, WebAssembly geblokkeerd); dat gebeurt asynchroon,
  // dus de foutgrens in MapPanel ziet het niet.
  const [failed, setFailed] = useState(false);

  // Kaart en achtergrond eenmalig opbouwen.
  useEffect(() => {
    if (!container.current) return;
    const osm = new WebTileLayer({ urlTemplate: OSM_TILES, copyright: OSM_COPYRIGHT, title: 'OpenStreetMap' });
    const mapView = new MapView({
      container: container.current,
      map: { basemap: { baseLayers: [osm], title: 'OpenStreetMap' } },
      center: NETHERLANDS.center,
      zoom: NETHERLANDS.zoom,
      constraints: { minZoom: 6, rotationEnabled: false },
      popup: { dockEnabled: false, dockOptions: { buttonEnabled: false } },
    });
    view.current = mapView;
    let active = true;
    mapView.when(undefined, () => { if (active && !mapView.destroyed) setFailed(true); });

    // De tegelserver kan onbereikbaar zijn; eigen lagen blijven dan bruikbaar.
    const probe = new Image();
    probe.onerror = () => callbacks.current.onBasemapUnavailable();
    probe.referrerPolicy = 'strict-origin-when-cross-origin';
    probe.src = OSM_PROBE;
    const layerError = mapView.on('layerview-create-error', (event: { layer: { id: string } }) => {
      if (!event.layer.id.startsWith('source-')) callbacks.current.onBasemapUnavailable();
    });

    const stationary = reactiveUtils.when(() => (mapView.stationary ? mapView.extent : null), (extent) => {
      const geographic = webMercatorUtils.webMercatorToGeographic(extent) as Extent;
      callbacks.current.onExtentChange([geographic.xmin, geographic.ymin, geographic.xmax, geographic.ymax]);
    });

    return () => {
      active = false;
      probe.onerror = null;
      layerError.remove();
      stationary.remove();
      mapView.destroy();
      view.current = null;
    };
  }, []);

  // Bronlagen opnieuw opbouwen bij nieuwe gegevens.
  useEffect(() => {
    const mapView = view.current;
    // Zonder features geen (lege) lagen: die zouden direct weer vervangen worden terwijl ArcGIS ze nog laadt.
    if (!mapView || props.features.length === 0) return;
    const byOperator = new Map<Operator, Graphic[]>(OPERATORS.map((o) => [o, []]));
    graphics.current = new Map();
    props.features.forEach((feature, index) => {
      const graphic = toGraphic(feature, index + 1);
      graphics.current.set(feature.id, graphic);
      byOperator.get(feature.properties.operator as Operator)?.push(graphic);
    });
    const layers = [
      ...OPERATORS.map((operator) => sourceLayer(operator, byOperator.get(operator) ?? [])),
      ...OPERATORS.map((operator) => markerLayer(operator, props.features.filter((f) => f.properties.operator === operator))),
    ];
    mapView.map?.addMany(layers);
    applyVisibility(mapView, callbacks.current.visible);
    return () => { mapView.map?.removeMany(layers); layers.forEach((layer) => layer.destroy()); };
  }, [props.features]);

  // Zichtbaarheid per bronlaag (lijnen en overzichtsmarker samen).
  useEffect(() => {
    if (view.current) applyVisibility(view.current, props.visible);
  }, [props.visible, props.features]);

  // Omlijning van het gekozen analysegebied.
  useEffect(() => {
    const map = view.current?.map;
    if (!map || !props.bbox) return;
    const [w, s, e, n] = props.bbox;
    const outline = new GraphicsLayer({ id: 'analysis-area', title: 'Gekozen gebied', listMode: 'hide' });
    outline.add(new Graphic({
      geometry: new Polygon({ rings: [[[w, s], [w, n], [e, n], [e, s], [w, s]]], spatialReference: WGS84 }),
      symbol: { type: 'simple-fill', color: [0, 0, 0, 0], outline: { color: [40, 40, 40, 0.9], width: 1.5, style: 'dash' } },
    }));
    map.add(outline, 0);
    return () => { map.remove(outline); outline.destroy(); };
  }, [props.bbox]);

  // Zoomen op opdracht (alle lagen, één bron of één asset met popup).
  useEffect(() => {
    const mapView = view.current;
    if (!mapView) return;
    const focus = props.focus;
    const all = [...graphics.current.values()];
    let target: Graphic[] = all;
    if (focus.kind === 'source') target = all.filter((g) => g.attributes.operator === focus.operator);
    if (focus.kind === 'feature') {
      const graphic = graphics.current.get(focus.id);
      target = graphic ? [graphic] : [];
    }
    const go = target.length > 0
      ? mapView.goTo(target, { animate: false }).then(() => {
        if (focus.kind === 'feature' && target[0]) {
          const shown = target[0].clone();
          shown.popupTemplate = popupTemplate;
          const location = shown.geometry?.extent?.center;
          // Een nieuwe filterkeuze vervangt de lagen en breekt de popup af (AbortError): niet onbehandeld laten.
          return mapView.openPopup(location ? { features: [shown], location } : { features: [shown] });
        }
        return undefined;
      })
      : props.bbox
        ? mapView.goTo(toExtent(props.bbox), { animate: false })
        : mapView.goTo(NETHERLANDS, { animate: false });
    go.catch(() => { /* een onderbroken zoom- of popupactie is geen fout */ });
  }, [props.focus]);

  // De container blijft (verborgen) bestaan zodat de view netjes kan worden opgeruimd.
  return (
    <>
      <div
        ref={container}
        className="map-canvas"
        role="application"
        aria-label="Kaart met bronlagen. Gebruik de tabel onder de kaart als toegankelijk alternatief."
        hidden={failed}
      />
      {failed && (
        <div className="map-canvas map-failed" role="alert">
          <p>
            De kaart kan in deze browser niet worden gestart (bijvoorbeeld zonder WebGL2 of WebAssembly).
            De tabel met assets en de inzichten hieronder blijven beschikbaar.
          </p>
        </div>
      )}
    </>
  );
}
