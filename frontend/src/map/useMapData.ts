import type { AssetFeature, AssetFilters, Insights, SnapshotInfo, SourceCatalog } from '../api/types';
import type { NetUnifyApi } from '../api/netunify';
import { useAsync } from '../useAsync';

/** Grens voor de kaart: maximaal 16 pagina's van 1000 (drie gebiedsimports van 5000 plus de vaste selecties). */
export const mapLimits = { pageSize: 1000, maxPages: 16 };

export interface MapData {
  catalog: SourceCatalog;
  features: AssetFeature[];
  /** Snapshots zoals vastgelegd bij de eerste assetpagina; alle vervolgpagina's horen bij dezelfde vector. */
  snapshots: SnapshotInfo[];
  /** true als er na maxPages nog een volgende pagina was. */
  truncated: boolean;
  insights: Insights;
  /** true als inzichten een andere publicatie lazen dan de kaart (publicatiewissel tijdens laden). */
  snapshotMismatch: boolean;
}

async function loadAssets(api: NetUnifyApi, filters: AssetFilters, signal: AbortSignal) {
  const first = await api.assets(filters, mapLimits.pageSize, { signal });
  const features = [...first.body.features];
  let next = first.next;
  let pages = 1;
  while (next !== null && pages < mapLimits.maxPages) {
    const page = await api.assetsNext(next, { signal });
    features.push(...page.body.features);
    next = page.next;
    pages++;
  }
  return { features, snapshots: first.body.metadata.snapshots, truncated: next !== null };
}

const snapshotKey = (snapshots: SnapshotInfo[]) => snapshots.map((s) => s.snapshotId).sort().join(',');

export function useMapData(api: NetUnifyApi, filters: AssetFilters) {
  const key = JSON.stringify(filters);
  return useAsync<MapData>(async (signal) => {
    const [catalog, assets, insights] = await Promise.all([
      api.sources({ signal }), loadAssets(api, filters, signal), api.insights(filters, { signal }),
    ]);
    return {
      catalog, ...assets, insights,
      snapshotMismatch: snapshotKey(assets.snapshots) !== snapshotKey(insights.snapshots),
    };
  }, [api, key]);
}
