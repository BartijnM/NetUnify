# Backend-TODO

Deze planning betreft uitsluitend de backendwerkstroom. Alleen afgeronde en gecontroleerde taken worden afgevinkt. Gedeelde afstemmingspunten staan in [scope en samenwerking](../docs/scope.md). De uitgevoerde broncontroles en ontwerpkeuzes staan in het [datasheet](docs/datasheet.md).

## Data en ontwerp

- [x] D01. Voer een kleine bronproef per bron uit en leg formaat, CRS, velden, volledigheid, voorwaarden en open vragen vast. Bevestig een werkende concrete Enexis-bron. Open bronvragen blijven zichtbaar in het datasheet.
- [x] D02. Kies discipline en bbox voor de eerste import, leg de mapping naar het infoschema vast en beschrijf toetsbare kwaliteitsmaten en bekende hiaten. Bewijs: Liander-LS-selectie met 23 records, handmatige controles en vastgelegde ontwerpkeuzes in het datasheet. Dit is geen voltooide import of automatische validatietest.
- [ ] D03. Rond de review van backendarchitectuur, infoschema en API-voorstel af. Bevestig open vragen, docent-review en integratieafspraken met de frontend. De lokale B01- en B02-proeven zijn uitgevoerd; de volledige review staat nog open.

## Huidige stand en eerstvolgende stap

B03 is afgerond voor de beperkte lokale selecties; de ontwikkelaar bevestigde op 7 december 2026 144 geslaagde tests en de gezamenlijke broncontrole met 23/18/3 geaccepteerde assets en evenveel GeoJSON-features. Zie [B03](docs/b03-drie-bronnen.md).

B04 bevat nu het interne jobmodel met bewaakte start, slagen, falen, voltooide annulering en retry met eigen job-ID en RetryOf, plus een lokale opslagklasse voor toevoegen en ophalen op ID. De ontwikkelaar bevestigde build en 187 geslaagde tests op 8 december 2026. De assistent heeft code en tests gelezen en deze controles niet opnieuw uitgevoerd. De opslag is in Program.cs als singleton geregistreerd. De scoped ImportJobService gebruikt haar voor het aanmaken, bewaren en ophalen van jobs. Zes aanvullende servicetests zijn toegevoegd; de ontwikkelaar bevestigde geslaagde build en testuitvoering (verwacht totaal 193, exacte telling voor deze stap niet afzonderlijk gemeld). Routes en workers gebruiken deze service nog niet. Gegevens bestaan alleen binnen de opslaginstantie. Werkelijke jobuitvoering, annuleringsverzoeken, begrenzing, duurzame opslag en claims, retry-inplanning, export en audit blijven open. D03 en frontendintegratie blijven eveneens open. Verdere implementatie volgt in kleine stappen met code, uitleg en gerichte controles.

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
- [x] B03. Voeg Enexis en Stedin toe en lever herleidbare assets uit drie bronnen in hetzelfde model. Gecontroleerd voor de lokale selecties: Liander-LS en Enexis-MS met eigen vaste RD-bbox, Stedin-MS met de eerste drie actieve records uit een exacte bestandsversie. De ontwikkelaar bevestigde 144 geslaagde tests en 23/18/3 geaccepteerde assets met evenveel GeoJSON-features. Categorieën en selectiegrenzen zijn vastgelegd; volledige dekking en onderlinge vergelijkbaarheid zijn niet aangetoond. Zie [B03](docs/b03-drie-bronnen.md).
- [ ] B04. Voeg begrensde, annuleerbare jobs, quarantaine, retry, export en audit toe. Test dubbele verwerking, falen en herstel.
  - [x] Eerste jobmodel: ImportJob met eigen job-ID, verplichte brongegevens, UTC-aanmaaktijd en bewaakte overgang van queued naar running. Herhaald starten en starten vóór aanmaak worden geweigerd. De ontwikkelaar bevestigde build en 154 geslaagde tests, waaronder 10 nieuwe jobmodelgevallen. Duurzame claims en jobuitvoering volgen later.
  - [x] Succesvol afronden: Succeed bewaakt de overgang van Running naar Succeeded en bewaart FinishedAt in UTC. Afronden vóór de starttijd, zonder start of voor de tweede keer wordt geweigerd; een afgeronde job kan niet opnieuw starten. Vijf aanvullende tests zijn toegevoegd; de ontwikkelaar bevestigde geslaagde build en testuitvoering.
  - [x] Mislukt afsluiten: Fail bewaakt de overgang van Running naar Failed en bewaart FinishedAt in UTC. Afsluiten vóór de starttijd of vanuit Queued, Succeeded of Failed wordt geweigerd. Vijf aanvullende tests controleren tijdgrenzen, UTC en behoud van toestand; de ontwikkelaar bevestigde build en 164 geslaagde tests voor de volledige suite.
  - [x] Annulering in het jobmodel: Cancel registreert een voltooide annulering vanuit Queued of Running, met UTC-eindtijd en behoud van StartedAt. Tijdgrenzen en verdere overgangen vanuit eindstatussen worden bewaakt. Acht aanvullende testgevallen zijn toegevoegd; de ontwikkelaar bevestigde geslaagde build en testuitvoering. Een annuleringsverzoek, CancellationToken en daadwerkelijk stoppen van verwerking volgen bij de jobuitvoering.
  - [x] Retry in het jobmodel: CreateRetry maakt vanuit Failed of Cancelled een nieuwe Queued-poging met eigen job-ID, dezelfde operator en dataset en RetryOf naar de direct vorige poging. De vorige poging blijft behouden; een retry vóór de vorige eindtijd wordt geweigerd. Tien aanvullende testgevallen zijn toegevoegd; de ontwikkelaar bevestigde geslaagde build en testuitvoering. Inplanning, uitvoering en bescherming tegen dubbele retry-aanvragen volgen later.
  - [x] Lokale jobopslag: InMemoryImportJobStore voegt jobs per job-ID toe zonder bestaande invoer te overschrijven en haalt dezelfde jobobjecten op; een onbekende ID levert null op. Vijf tests controleren toevoegen, dubbele toevoegingen, onbekende ID, null-invoer, afzonderlijke jobs en gelijktijdige toevoegingen. De ontwikkelaar bevestigde build en 187 geslaagde tests. De afzonderlijke registratiestap staat hieronder; duurzame opslag, begrenzing en workerclaims volgen later.
  - [x] Gedeelde opslagregistratie: Program.cs registreert InMemoryImportJobStore met AddSingleton. De ontwikkelaar bevestigde geslaagde build en testuitvoering; er zijn geen nieuwe testgevallen toegevoegd. Gebruik vanuit services en routes volgt later. De registratie biedt geen gedeelde opslag tussen processen of behoud bij herstart.
  - [x] Jobservice: ImportJobService maakt Queued-jobs aan, bewaart ze in de gedeelde opslag en haalt ze op ID op. De service is scoped geregistreerd. Zes tests controleren de samenwerking met model en opslag, gedeelde opslag tussen service-instanties en foutgevallen; de ontwikkelaar bevestigde geslaagde build en testuitvoering. Routes, daadwerkelijke uitvoering en bescherming tegen dubbele aanvragen volgen later.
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
- [x] Herhaal de volledige suite in de eigen checkout. De later door de ontwikkelaar bevestigde suite van 144 geslaagde tests bevat de 42 B02-tests; zie de B03-afronding van 7 december 2026.

De eerdere 34 tests betroffen de CRS-stand; daarna volgde de transferlimiettest (35) en deze aanvulling (42). B02 blijft afgevinkt voor de beperkte lokale selectie. Andere hoofdpunten worden hiermee niet afgerond.
