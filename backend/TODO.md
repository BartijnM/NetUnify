# Backend-TODO

Deze planning betreft uitsluitend de backendwerkstroom. Alleen afgeronde en gecontroleerde taken worden afgevinkt. Gedeelde afstemmingspunten staan in [scope en samenwerking](../docs/scope.md). De uitgevoerde broncontroles en ontwerpkeuzes staan in het [datasheet](docs/datasheet.md).

## Data en ontwerp

- [x] D01. Voer een kleine bronproef per bron uit en leg formaat, CRS, velden, volledigheid, voorwaarden en open vragen vast. Bevestig een werkende concrete Enexis-bron. Open bronvragen blijven zichtbaar in het datasheet.
- [x] D02. Kies discipline en bbox voor de eerste import, leg de mapping naar het infoschema vast en beschrijf toetsbare kwaliteitsmaten en bekende hiaten. Bewijs: Liander-LS-selectie met 23 records, handmatige controles en vastgelegde ontwerpkeuzes in het datasheet. Dit is geen voltooide import of automatische validatietest.
- [ ] D03. Rond de review van backendarchitectuur, infoschema en API-voorstel af. Bevestig open vragen, docent-review en integratieafspraken met de frontend. De lokale B01- en B02-proeven zijn uitgevoerd; de volledige review staat nog open.

## Toestemming en eerstvolgende stap

De [lokale B01-proef](docs/b01-jobsproef.md) mag starten vóór afronding van de volledige D03-review. Dit is een beperkte wijziging van de eerdere afspraak om alle featurecode te laten wachten. De frontendbouwer wordt later betrokken. Buiten deze proef blijven de relevante open ontwerp- en reviewvragen eerst te behandelen. De lokale jobsproef is gebouwd en handmatig gecontroleerd. Op 24 november zijn RD New als intern CRS, MultiLineString, NetTopologySuite en de transformatierichting besproken en is stapsgewijs doorgegaan met de lokale B02-proef. Die proef is nu gecontroleerd. Op 26 november is de afzonderlijke WGS84-transformer met ProjNET 2.1.0 gebouwd en tegen het NSGI-referentiepunt getest binnen een voorlopige tolerantie van 0.00001 graad per as. Inmiddels zijn de GeoJSON-mapper en twee Development-routes aangesloten; de ontwikkelaar bevestigde HTTP 200, application/geo+json, 23 features bij 23 geaccepteerde assets en destijds 20 geslaagde tests. Inmiddels is de CRS-metadata-controle in LianderConnector gebouwd; de ontwikkelaar bevestigde de build en 34 geslaagde tests, inclusief 14 connector-CRS-testgevallen. De live Development-sample-route is daarna opnieuw gecontroleerd met 23 gelezen, 23 geaccepteerd, 0 in quarantaine, countsBalance true en errors []. Ook de afzonderlijke GeoJSON-route is opnieuw gecontroleerd: HTTP 200, application/geo+json, FeatureCollection en 23 features. Het afgebakende CRS-vervolg is daarmee afgerond; de open review- en implementatiepunten hieronder blijven gelden. Verdere nauwkeurigheidscontrole en de volledige D03-review blijven open.

## Backendimplementatie

- [ ] B01. Maak de eerste integratieslice met een jobs-endpoint en fictieve data in het afgesproken DTO. De lokale backendproef is gebouwd en handmatig gecontroleerd; frontendkoppeling en afstemming volgen later.
  - [x] Voorbereiding: SDK-inventarisatie en selectie van .NET 10 gemeld; projectindeling, jobsvelden, antwoordverpakking, tellingen en scheiding controller/service/DTO besproken en akkoord voor de lokale proef.
  - [x] Maak het API-project en controleer build en lokale start. Uitvoering door de ontwikkelaar bevestigd.
  - [x] Bouw en controleer het jobs-antwoord volgens het API-contract: fictieve gegevens, vaste sortering, tellingen en lege lijst. HTTP 200 voor gevuld en leeg antwoord bevestigd; fictieve jobs daarna hersteld.
  - [ ] Stem het voorlopige contract af met de frontendwerkstroom en controleer de daadwerkelijke frontendkoppeling.
- [x] B02. Bouw de eerste Liander-connector, mappingversie en validatie volgens D02. Test geldige assets, ontbrekende en dubbele bron-ID's, ongeldige geometrie, onbekende optionele waarden en de gebiedsgrens. Bewijs voor de lokale vaste RD-selectie: 23 gelezen/geaccepteerd, 0 in quarantaine en 15 door de ontwikkelaar bevestigde geslaagde tests. De grenscontrole bewijst behoud van volledige geometrie tijdens mapping; intersects wordt aan Liander doorgegeven. De afzonderlijke WGS84-transformer is inmiddels gebouwd en met drie extra tests gecontroleerd. GeoJSON is lokaal via Development-routes beschikbaar. De CRS-metadata-controle is inmiddels gebouwd en met vaste tests gecontroleerd. Het publieke assets-endpoint, verdere nauwkeurigheidscontrole, paginering, opslag en duurzame jobuitvoering zijn vervolgwerk.
  - [x] WGS84-vervolg: bouw een afzonderlijke transformer en controleer het NSGI-referentiepunt, behoud van de oorspronkelijke RD-lijn, meerdere paden en puntvolgorde, en afkeur van een verkeerd invoer-SRID. Bij deze stap bevestigde de ontwikkelaar 18 geslaagde tests; de tolerantie is voorlopig. De latere lokale GeoJSON-koppeling staat hieronder.
  - [x] Lokaal GeoJSON-vervolg: plaats de GeoJSON-opbouw in AssetGeoJsonMapper en voeg de Development-route /dev/liander/geojson toe. Twee vaste mappertests en handmatig HTTP 200, application/geo+json en 23 features bij 23 geaccepteerde assets bevestigd; bij deze stap telde de volledige suite 20 geslaagde tests. Dit rondt het publieke assets-endpoint of duurzame export niet af.
  - [x] CRS-vervolg: controleer voor het uitlezen van features dat spatialReference.wkid 28992 is en dat latestWkid, indien aanwezig, eveneens 28992 is. Build en 34 geslaagde tests door de ontwikkelaar bevestigd; 14 nieuwe connectorgevallen testen acceptatie en afkeur met vaste HTTP-antwoorden. De herhaalde live sample-controle staat hieronder afzonderlijk vastgelegd.
  - [x] Controleer de live Development-sample-route opnieuw na toevoeging van de CRS-metadata-controle. De ontwikkelaar bevestigde mappingVersion liander-lv-v1, 23 gelezen, 23 geaccepteerd, 0 in quarantaine, countsBalance true en errors [].
  - [x] Controleer de afzonderlijke Development-GeoJSON-route opnieuw na toevoeging van de CRS-metadata-controle. De ontwikkelaar bevestigde HTTP 200, application/geo+json, FeatureCollection en 23 features.
- [ ] B03. Voeg de andere twee connectors toe en lever herleidbare assets uit drie bronnen in hetzelfde model. Bevestig eerst passende kabelcategorieën en dekking.
- [ ] B04. Voeg begrensde, annuleerbare jobs, quarantaine, retry, export en audit toe. Test dubbele verwerking, falen en herstel.
- [ ] B05. Lever kwaliteit, materiaal-/spanningsmix en dichtheid of vergelijking via de API. Test lege selecties, nulnoemers en onbekende waarden.

## Backendcloud en oplevering

- [ ] I01. Review App Service en databasekeuze. Richt Entra Analyst/Admin, managed identity en Key Vault in. Bewijs in de API dat een Analyst geen import mag starten en een Admin wel.
- [ ] I02. Voeg backendbuild en tests als PR-checks toe en maak backenddeployment vanaf main reproduceerbaar. Stem gedeelde CI, reviewvorm en publicatiemoment af.
- [ ] I03. Werk backendstartinstructies, API-URL, configuratie, bronvermelding en beperkingen bij na verificatie. Stem API-toegang en de casusgrens af met de frontendwerkstroom.
- [ ] I04. Lever backendbewijs voor de gezamenlijke demo van 5–8 minuten: import, kwaliteit, drie bronnen, foutpad, export, mappingversie, rollen en groene pipeline. Stem de frontendkoppeling en demo af.

Eventuele AI-uitbreidingen worden pas na de oplevering afzonderlijk beoordeeld.

## 4 december 2026 — B02-foutpaden

- [x] Controleer het afgekapt-antwoordpad met TruncatedResponseIsRejected; de ontwikkelaar bevestigde de test.
- [x] Voeg zeven connectorfout-/grensgevallen toe; in de geïsoleerde pakketkopie zijn 42 tests geslaagd. Zie [B02-afronding](docs/b02-afronding.md).
- [ ] Herhaal de volledige suite na toepassing van het B02-pakket in de eigen checkout, vóór de commit.

De eerdere 34 tests betroffen de CRS-stand; daarna volgde de transferlimiettest (35) en deze aanvulling (42). B02 blijft afgevinkt voor de beperkte lokale selectie. Andere hoofdpunten worden hiermee niet afgerond.
