# Bestandsschets backend

## Aanwezige bestanden op 7 december 2026

Onderstaande paden vallen onder `backend/NetUnify.Api/`. De drie bronpaden leveren hetzelfde model, met eigen lees- en mappingregels. De ontwikkelaar bevestigde 144 geslaagde tests en de [B03-eindcontrole](b03-drie-bronnen.md).

| Bestand of bestanden | Verantwoordelijkheid |
| --- | --- |
| `Program.cs` | Applicatiestart, serviceregistratie en zes bronroutes binnen Development |
| `Controllers/JobController.cs` | JobsController voor GET /api/v1/jobs |
| `Services/JobService.cs` | Levert en sorteert drie fictieve jobs |
| `Contracts/JobDto.cs`, `JobsResponseDto.cs` | Jobs-antwoord; JobDto.cs bevat ook JobCountsDto |
| `Connectors/LianderConnector.cs` | Live ArcGIS-query voor vaste LS-bbox, bronfouten, transferlimiet en CRS |
| `Connectors/EnexisConnector.cs` | Live provinciale ArcGIS-query voor vaste MS-bbox, antwoordstructuur, transferlimiet en CRS |
| `Connectors/StedinConnector.cs` | Leest maximaal drie actieve lokale shapefile-records en berekent een hash over vijf bestandscomponenten |
| `Mapping/ArcGisGeometryMapper.cs` | Gedeelde controle en omzetting van Esri JSON-lijnpaden naar RD-MultiLineString |
| `Mapping/LianderGeometryMapper.cs` | Wrapper rond ArcGisGeometryMapper |
| `Mapping/LianderAssetMapper.cs`, `EnexisAssetMapper.cs` | Bron-ID en assetkenmerken; Enexis normaliseert ook spanningseenheden |
| `Mapping/StedinAssetMapper.cs` | Fysiek recordnummer plus oorspronkelijke ID, snapshotgebonden SourceDataset en MS-kenmerken |
| `Mapping/StedinGeometryMapper.cs` | Controleert en kopieert LineString/MultiLineString naar RD-MultiLineString |
| `Mapping/RdPrjValidator.cs` | Controleert de RD-definitie in Stedin-PRJ-metadata |
| `Services/LianderImportProcessor.cs`, `EnexisImportProcessor.cs`, `StedinImportProcessor.cs` | Per bron ID-controle, dubbele sleutels, mapping, quarantaine en tellingen |
| `Models/Asset.cs` | Gemeenschappelijk intern assetmodel |
| `Models/ImportResult.cs` | Resultaat met mappingversie, assets en QuarantineRecord |
| `Mapping/RdToWgs84Transformer.cs` | Maakt een WGS84-geometriekopie via ProjNET 2.1.0 |
| `Mapping/AssetGeoJsonMapper.cs` | Maakt één Feature per asset met bronproperties en WGS84-MultiLineString |

## Huidige aanroepketen

Iedere bronroute in Program.cs roept de eigen connector en importprocessor aan. De processor gebruikt de bronmapper en levert ImportResult. De sample-route toont een samenvatting; de GeoJSON-route geeft de assets via AssetGeoJsonMapper en RdToWgs84Transformer terug als FeatureCollection met `application/geo+json`. Alleen de Liander-sample bevat zelf ook GeoJSON; Enexis en Stedin tonen assetvoorbeelden.

De vaste voorbeeld-job-ID's eindigen op 10, 20 en 30. Asset-GUID's worden per verwerking opnieuw gemaakt. De jobs-controller en JobService staan los van de bronroutes: er is geen echte jobplanning of opslagkoppeling.

## Voorgesteld vervolg

ImportService, ImportWorker, opslagklassen, AssetsController en InsightsController zijn nog voorstellen. Een toekomstige worker kan de bestaande connectors en processors aansturen en resultaten aan duurzame jobs koppelen. Die koppeling, retry, export, audit en rolcontrole moeten nog worden ontworpen, gebouwd en gecontroleerd.

Zie [gegevensoverzicht](gegevensoverzicht.md), [datasheet](datasheet.md) en [architectuur](architectuur.md). **Geen KLIC en geen informatie voor graafveiligheid.**
