# B05 — Assets- en inzichten-API

## Status — 10 december 2026

B05 is gebouwd op features/b05-inzichten voor de drie beperkte lokale profielen met SQLite. De assistent heeft de volledige suite uitgevoerd: **458 geslaagd, 0 mislukt, 1 overgeslagen (459 totaal)**. De 419 bestaande geslaagde tests blijven slagen; 39 nieuwe B05-controles slagen. De optionele live SQL Server-providercontracttest blijft overgeslagen zonder testserver.

Tests gebruiken tijdelijke SQLite-databases met vaste fixture-assets en de testhostidentiteit. Er zijn **geen live bronaanroepen** gedaan en de lokale demodatabase is niet gewijzigd. Dit is geen hernieuwde controle van de historische 23/18/3 bronrecords.

## Routes

Beide routes vallen onder /api/v1, vereisen Analyst of Admin en muteren niets; CSRF is daarom niet nodig. Zonder sessie 401, zonder leesrol 403.

| Route | Gedrag |
| --- | --- |
| GET /assets | application/geo+json FeatureCollection van gekozen gepubliceerde snapshots, versievast gepagineerd |
| GET /insights | importkwaliteit, selectiemix en gebiedsgebonden dichtheid voor dezelfde snapshotkeuze en leesfilters |

Filters (beide routes): operator (Liander/Enexis/Stedin, hoofdletterongevoelig), voltageClass (LV/MV), material (exacte, hoofdlettergevoelige waarde; max. 128 tekens), bbox en jobId. GET /assets heeft daarnaast limit (standaard 100, maximaal 200) en cursor. Onbekende, dubbele of lege parameters geven 400/INVALID_REQUEST.

## Snapshotkeuze en versievaste paginering

Zonder jobId kiest de eerste assetpagina de huidige publicatie per bronprofiel. Operator en spanningsklasse zijn hier profielkenmerken: voltageClass=LV kiest dus alleen het Liander-LS-profiel en zet geen MS-bron op nul. Met jobId wordt uitsluitend de snapshot van die geslaagde poging gelezen; een onbekende job geeft 404, een niet-geslaagde 409/RESULT_NOT_AVAILABLE.

De gekozen snapshot-ID's worden in metadata.snapshots teruggegeven (met jobId, profiel, mappingversie, concrete sourceDataset, tijden en current) en in de beschermde cursor vastgelegd. Vervolgpagina's lezen uitsluitend die versievector, ook als intussen een nieuwe import is gepubliceerd. Snapshots en hun assets zijn onveranderlijk; de sortering is de lowercase asset-GUID met binaire collation. Er is geen offset.

De cursor gebruikt dezelfde Data Protection-keyring als jobs/errors/audit en is gebonden aan scope assets, actor, limiet, alle genormaliseerde filters en de snapshotvector. Hij verloopt 30 minuten na de eerste pagina; vervolgpagina's verlengen dat niet. Gewijzigde filters/limiet, een andere actor, een cursor van een andere lijst, wijziging of verloop geven 400/INVALID_CURSOR. Een volgende pagina staat in de Link-header (rel=next, met limit, filters en cursor) en in metadata.nextCursor.

Features bevatten id (asset-GUID) en de properties jobId, sourceRecordId, operator, sourceDataset, mappingVersion, discipline, assetType, voltageClass, voltageKv en material. Onbekend blijft null. Geometrie is een WGS84-kopie van de volledige opgeslagen RD-lijn, zonder crs-member.

## Bbox

De bbox is WGS84 west,zuid,oost,noord. Toegestaan: vier eindige decimale getallen zonder exponent of spaties, west < oost, zuid < noord, lengtegraad 3–8, breedtegraad 50–54 (grenzen inclusief) en per as een span van maximaal 0,1 graad. Anders 400/INVALID_BBOX.

De bbox wordt met verdichte randen (16 punten per zijde) naar een RD-polygoon omgezet met de bestaande ProjNET-benadering in omgekeerde richting. De database selecteert kandidaten op de opgeslagen RD-envelop; NetTopologySuite bepaalt daarna precies intersects. Assets worden **niet** afgeknipt: kaart, assetpagina's en exports behouden de volledige lijn. De bronselectie van de import verandert niet.

Gemeten rondreis RD → WGS84 → RD: circa 1,2 cm afwijking per hoekpunt (test op 5 cm tolerantie). Dat is voldoende voor deze leesfilter en dichtheid, maar geen RDNAPTRANS-nauwkeurigheid.

## Inzichten

Het antwoord bevat snapshots, filters, importQuality, selection, density en notes.

**importQuality** (per gekozen snapshot) beschrijft de volledige import, los van bbox en materiaalfilter: read/accepted/quarantined, geaccepteerd en afgekeurd percentage, quarantaine per reasonCode, ID-volledigheid, extra duplicaatvoorkomens, wegens duplicaat afgekeurde records, geometrische bruikbaarheid en het aandeel geaccepteerde assets met bekende kV/materiaal. geometriesUsable blijft null met NOT_MEASURED: die controle is bij duplicaten niet uitgevoerd en wordt niet uit quarantainecodes afgeleid. Ontbrekende kwaliteitscounters zijn null/NOT_MEASURED; percentages met noemer nul zijn null/ZERO_DENOMINATOR.

**selection** telt de geaccepteerde assets na alle leesfilters: aantal, volledige (niet-geknipte) RD-lengte en mix per operator, spanningsklasse, voltageKv en materiaal. Onbekend verschijnt als value null; bij nul assets zijn alle percentages null.

**density** gebruikt per snapshot een expliciet RD-analysegebied:

- zonder bbox de vaste RD-bronselectie (Liander, Enexis);
- met bbox de doorsnede van die bronselectie en de naar RD omgezette bbox, zodat gebied buiten de importselectie de dichtheid niet verdunt;
- Stedin heeft geen analysegebied: null/NO_ANALYSIS_AREA;
- een bbox buiten de bronselectie: null/AREA_OUTSIDE_SOURCE_SELECTION.

Alleen een kopie van iedere lijn wordt op het analysegebied geknipt; de opgeslagen WKB blijft volledig (getest via repository en export). Uitkomst: clippedLengthMeters, areaKm2, metersPerKm2 en de gebiedsdefinitie (kind, EPSG:28992, sourceBbox, requestBbox). density.combined is alleen gevuld bij precies één gekozen snapshot; bij meerdere bronnen is hij null/MULTIPLE_SOURCE_AREAS en meldt notes SELECTIONS_NOT_COMPARABLE. De drie bronselecties (verschillende gebieden, LS tegenover MS) worden niet als gelijkwaardige volledige netten vergeleken. Een geslaagde lege import in een gedefinieerd gebied geeft gemeten 0, geen null.

Afwijking van de eerdere contracttekst: die stond met expliciete bbox een gezamenlijke dichtheid over de bbox toe. Omdat de importselecties slechts 200 × 200 m zijn, zou dat bij een kaartvenster een misleidend lage dichtheid geven. De doorsnede met de bronselectie en het ontbreken van een gezamenlijke dichtheid over meerdere bronnen zijn bewust strenger.

## Uitgevoerde controles

- 401 zonder sessie, 403 zonder leesrol; lege database geeft een lege FeatureCollection, nul assets, null-percentages en NO_SNAPSHOT.
- Versievaste paginering: tien assets in pagina's van drie; tussen pagina 1 en 2 wordt een nieuwe Liander-import gepubliceerd. Alle oorspronkelijke assets precies één keer, geen nieuwe, dezelfde snapshotvector op iedere pagina, juiste Link-header. Een nieuwe eerste pagina toont de nieuwe publicatie.
- Cursor: geldige vervolgpagina met hoofdletterverschil in operator; afkeur bij gewijzigde limiet, operator, bbox, materiaal, spanningsklasse, wijziging, jobs-cursor, andere actor en verloop.
- Negen ongeldige queries (INVALID_REQUEST), achttien ongeldige of te grote bboxen (INVALID_BBOX) en drie geldige randgevallen.
- Bbox selecteert alleen intersecterende assets; de geretourneerde lijn is volledig met alle punten. importQuality blijft de volledige import; dichtheid knipt alleen een kopie.
- Kwaliteit/mix met duplicaatcounters, onbekende kV/materiaal, materiaalfilter (hoofdlettergevoelig), dichtheid 2500 m/km².
- Noemer nul en niet-gemeten counters null, met verklaring.
- Dichtheid 5000 m/km² voor één Liander-lijn van 300 m binnen 0,04 km²; Stedin NO_ANALYSIS_AREA; meerdere bronnen MULTIPLE_SOURCE_AREAS; bbox buiten de bron AREA_OUTSIDE_SOURCE_SELECTION. Repository en export behouden de lijn van 300 m.
- Historische jobId-snapshot, current-vlag, 409 voor mislukte/wachtende job en 404 voor onbekende job.
- Omgekeerde transformatie: geldige RD-polygoon en hoekpunten binnen 5 cm.

Build zonder compiler-/analyzerwaarschuwingen. NuGet-audit (inclusief transitieve pakketten) meldt geen bekende kwetsbare pakketten; geen algemene veiligheidsgarantie.

In vier volledige runs faalde één keer de bestaande B04-test RealConnectorsAndProcessorsPublishTheirProfile (Enexis), in een opvallend trage run; drie volledige runs en drie gerichte runs slaagden. De testfixture gebruikt een bron-HTTP-time-out van 1 seconde. Dit lijkt timinggevoeligheid onder belasting en raakt geen B05-code, maar is niet opgelost.

## Grenzen

- Queries zijn begrensd door de vaste profielen (maximaal 100 records per Liander/Enexis-snapshot en 3 voor Stedin). Inzichten lezen alle assets van de gekozen snapshots in het geheugen; er is geen landelijke ruimtelijke index of schaalbaarheid geclaimd.
- GET /insights kiest bij ieder verzoek de actuele publicatie (of jobId); hij neemt geen assetcursor over. Vergelijk metadata.snapshots van beide antwoorden om een publicatiewissel te herkennen.
- De SQL Server-vertaling van de snapshotfilter is niet live gecontroleerd; SQLite is het lokale doel.
- Echte Stedin-bestanden ontbreken nog in data/stedin. In C:\Users\barti\Downloads\Middenspanningsverbindingen staan vijf bestanden; ze zijn niet verplaatst of geïmporteerd.

## Controleren

~~~powershell
dotnet restore backend/NetUnify.Api.Tests/NetUnify.Api.Tests.csproj
dotnet test NetUnify.sln --no-restore --verbosity minimal
~~~

Handmatig vereist de route een sessie; die volgt met lokale accounts in I01. Tot dan geeft GET /api/v1/assets zonder sessie terecht 401.

**Geen KLIC en geen informatie voor graafveiligheid.**
