# B03 — Drie bronnen in hetzelfde assetmodel

## Status en bewijs op 7 december 2026

B03 is afgerond voor drie beperkte lokale selecties. De ontwikkelaar bevestigde 144 geslaagde automatische tests, afzonderlijke GeoJSON-controles met HTTP 200 en `application/geo+json`, en onderstaande gezamenlijke controle van sample- en GeoJSON-routes. Deze documentatiestap heeft de tests en live queries niet opnieuw uitgevoerd.

| Bron | Gelezen | Geaccepteerd | Quarantaine | GeoJSON-features | Balans | Aantallen gelijk | Operator |
| --- | ---: | ---: | ---: | ---: | --- | --- | --- |
| Liander | 23 | 23 | 0 | 23 | true | true | Liander |
| Enexis | 18 | 18 | 0 | 18 | true | true | Enexis |
| Stedin | 3 | 3 | 0 | 3 | true | true | Stedin |

Balans betekent `read = accepted + quarantined`; de featuretelling moet gelijk zijn aan `accepted`. De gezamenlijke controle is uitgevoerd vanuit PowerShell via de bestaande routes; er is geen extra gecombineerd endpoint.

## Bronnen, categorieën en selectie

| Bron | Selectie in deze implementatie | Mappingversie | SourceDataset |
| --- | --- | --- | --- |
| Liander | LS, laag 112; RD-bbox `[210650,467800,210850,468000]` | `liander-lv-v1` | `Liander_Open_Data_Elektra/112` |
| Enexis | MS, provinciale laag 2; RD-bbox `[252500,608250,252700,608450]` | `enexis-mv-v1` | `ProvincieGroningen/EnergieEnexis/2` |
| Stedin | MS; eerste drie actieve shapefile-records in bestandsvolgorde, zonder bbox | `stedin-mv-v1` | `Stedin/Middenspanningsverbindingen/{snapshotId}` |

De ArcGIS-query's gebruiken intersects en behouden volledige lijnpaden. Ze vragen maximaal 100 records op en stoppen bij een gemelde transferlimiet; paginering is niet gebouwd. Enexis controleert ook antwoordstructuur en `esriGeometryPolyline`. Beide connectors vereisen `wkid = 28992` en, indien aanwezig, `latestWkid = 28992`.

De provinciale Enexis-publicatie beschrijft Noord-Nederland; exacte dekking en peildatum blijven open. De Stedin-publicatie betreft middenspanningsverbindingen in het verzorgingsgebied, met uitsluitingen zoals aansluitkabels, buiten gebruik gestelde kabels en kabels uitsluitend voor openbare verlichting. Deze drie selecties hebben verschillende gebieden en spanningsklassen. De controle bewijst verwerking van de selecties, geen landelijke dekking of inhoudelijk vergelijkbare netten. Datasetvragen en bronvermeldingen staan in het [datasheet](datasheet.md).

## Mapping en validatie

Alle bronnen leveren `Asset`, met `electricity`, `cable` en een nieuwe asset-GUID. Intern is de geometrie een MultiLineString in RD New. Onbekend materiaal blijft `null`. Liander gebruikt `LV` met onbekende exacte spanning. Enexis gebruikt `MV`; een positieve eindige spanning wordt van `V` naar kV omgerekend of bij `kV` overgenomen. Onbekende eenheden en onbruikbare waarden leveren `null`. Stedin gebruikt `MV` met onbekende exacte spanning; `Id` en `Naam` geven geen betrouwbare kV-waarde.

Liander en Enexis gebruiken `OBJECTID` als bron-ID. De gedeelde `ArcGisGeometryMapper` controleert lijnpaden en coördinaten; `LianderGeometryMapper` roept deze aan. Stedin gebruikt `StedinGeometryMapper`, die LineString naar MultiLineString omzet of meerdere paden kopieert. Ongeldige of lege paden, niet-eindige coördinaten, te korte lijnen en lijnen zonder verschillende punten worden afgekeurd. Volledige paden en puntvolgorde blijven behouden; de geometrie wordt niet op de bbox afgeknipt.

Iedere bron heeft een eigen importprocessor. Eerst worden ID's gelezen en alle voorkomens van dubbele technische sleutels afgekeurd; daarna volgt geometrievalidatie en mapping. Recordfouten komen in `QuarantineRecord` met reden en recordverwijzing. Een ongeldig bronantwoord, fout CRS of ongeldige Stedin-snapshotcontext stopt de verwerking als geheel.

## Stedin-bestanden en herleidbaarheid

De connector leest lokaal `data/stedin/Middenspanningsverbindingen` met extensies `.shp`, `.shx`, `.dbf`, `.prj` en `.cpg`. De bestanden zijn eenmalig uit de officiële ZIP uitgepakt; de connector downloadt niet. `RdPrjValidator` controleert de RD-projectie, datum, ellipsoïde, eenheden, assen en projectieparameters. De CPG moet UTF-8 of 65001 vermelden. Verwijderde DBF-records worden overgeslagen, met behoud van het fysieke recordnummer.

Het oorspronkelijke `Id = 239753` komt drie keer voor. De technische bron-ID combineert daarom het fysieke recordnummer met de getrimde en URL-geëscapete oorspronkelijke ID: `1:239753`, `2:239753`, `3:239753`. Deze verwijzing is alleen bedoeld binnen de exacte bestandsversie.

De snapshot-ID is SHA-256 over de aaneengeschakelde **binaire SHA-256-hashes** van de vijf componenten, in vaste volgorde `.shp`, `.shx`, `.dbf`, `.prj`, `.cpg`. De lowercase hexuitvoer wordt opgenomen in `SourceDataset`. Opnieuw lezen van dezelfde bestanden gaf in twee tabbladen dezelfde waarde:

```text
d09d36428a8777773f4b056ccc03723a256ca5c204a07baf7d24d6c875ae2320
```

De ZIP is 276.452.152 bytes; de vijf uitgepakte componenten samen ongeveer 806 MB. De hash wordt per routeaanroep opnieuw berekend, zonder cache. Het hashkenmerk bewijst geen peildatum, herpublicatierecht of objectidentiteit tussen verschillende publicaties.

## Routes en tests

`Program.cs` registreert de twee HTTP-connectors en de lokale Stedin-connector. Binnen Development heeft iedere bron `/dev/{bron}/sample` en `/dev/{bron}/geojson`. Voorbeeld-job-ID's eindigen op 10, 20 en 30. De sample toont tellingen en bronvoorbeelden; GeoJSON wordt gedeeld opgebouwd via `AssetGeoJsonMapper` en `RdToWgs84Transformer`. De drie GeoJSON-routes leveren MultiLineString-features in WGS84, lengtegraad vóór breedtegraad. RD-geometrie blijft behouden. Spanning en materiaal zitten in het interne model, niet in de huidige GeoJSON-properties.

| Testgroep | Aantal |
| --- | ---: |
| B02: Liander-verwerking, connector, transformatie en GeoJSON | 42 |
| EnexisImportProcessorTests | 18 |
| EnexisConnectorTests | 32 |
| StedinImportProcessorTests | 24 |
| StedinConnectorTests | 28 |
| Totaal | 144 |

De nieuwe tests controleren onder meer bron-ID's, dubbele technische sleutels, optionele waarden en eenheden, geometriebehoud, bronfouten, CRS, queryparameters en annulering. Stedin gebruikt tijdelijke shapefile-fixtures voor recordselectie, verwijderde rijen, ontbrekende componenten, metadata en snapshotwijzigingen. Tests doen geen live downloads. De HTTP-routecontroles zijn handmatig uitgevoerd door de ontwikkelaar.

## Open vervolg

B04 blijft open: begrensde jobuitvoering, duurzame opslag, retry, herstel, export en audit. Het fictieve jobs-overzicht is nog onafhankelijk van de bronroutes. Het publieke assets-endpoint, frontendintegratie, beveiliging, pipeline en de volledige D03-review zijn niet afgerond. De transformatie heeft één onafhankelijk referentiepunt binnen een voorlopige tolerantie van 0.00001 graad per as; het betreft geen volledige RDNAPTRANS en geen aangetoonde nauwkeurigheid over het hele gebied.

**Open liggingsdata voor analyse en demonstratie. Geen KLIC en geen informatie voor graafveiligheid.**
