# Backendvoortgang

De historische onderdelen beschrijven de toenmalige stand. De meest recente stand staat onderaan.

## Ontwerpstart (historisch)

De casuseisen zijn vertaald naar een backendwerkstroom en een frontendwerkstroom binnen één repo. Een voorlopig datasheet, infoschema, API-contract en wireframes zijn opgesteld. De officiële bronpagina's zijn geraadpleegd. Bronrecords, CRS per dataset, importgedrag en kaartweergave waren op dat moment nog niet getest.

D01 was de volgende stap: een Liander-elektriciteitslaag kiezen en een klein sample inspecteren, een concrete Enexis-bron bevestigen en een Stedin-bestand onderzoeken. Reviewvorm en beschikbare Azure- en ArcGIS-omgeving waren nog niet bevestigd.

## Bronproeven afgerond (historisch)

Voor Liander, Enexis en Stedin is een kleine bronproef uitgevoerd. De uitkomsten zijn in het datasheet vastgelegd. D02 was de volgende stap: één kabelcategorie en één klein gebied kiezen voor de eerste import.

## 18 november 2026 — D02 en samenwerking

Backend en frontend worden door afzonderlijke ontwikkelaars binnen dezelfde repo uitgewerkt. Dit vervangt de eerdere beschrijving als individuele uitvoering. Er is nog geen frontendwerk toegevoegd; de frontendontwikkelaar heeft nog geen toegang tot de repo. De oude frontendschetsen en frontend-README zijn verwijderd.

Voor D02 is Liander-laagspanning (laag 112) gekozen. De RD-bbox is [210650, 467800, 210850, 468000], met intersects en behoud van volledige geometrie. De bronquery gaf 23 records. Handmatige controles bevestigen 23 ingevulde en unieke bron-ID's en niet-lege paden met minimaal twee verschillende x/y-punten. Het gecontroleerde veldschema bevat alleen OBJECTID en Shape__Length.

De mapping, onbekende kenmerken, bron-ID- en geometrieafkeur, vijf kwaliteitsmaten en het onderscheid tussen peildatum en ophaalmoment zijn vastgesteld. De regels en beperkingen staan in het [datasheet](docs/datasheet.md). D02 is als ontwerptaak afgerond; automatische validatie, coördinatentransformatie en importgedrag zijn nog niet getest. Er is geen featurecode toegevoegd.

De volgende stap is **D03**: backendarchitectuur en API-contract reviewen, integratie met de frontend afstemmen en docent-review bevestigen. Hosting, database, API-bbox-CRS, interne geometrieopslag, mappingversie, bron-ID-stabiliteit en beschikbare Azure-/ArcGIS-omgeving blijven te beoordelen.

De eerdere Git-publicatie en eventuele merge zijn niet gecontroleerd. Bij de documentatiebewerkingen zijn geen Git-commando's uitgevoerd.

## 18 november 2026 — Documentatie opgeschoond

Backendtaken en voortgang staan uitsluitend onder `backend/`. Het datasheet en de architectuur staan onder `backend/docs/`. Alleen gedeelde documenten staan rechtstreeks onder `docs/`: het API-contract en de scope. De oude doorverwijzingsbestanden en lege documentatiesubmappen zijn verwijderd. De root-README biedt een overzicht van de repo. Alle documentatie is neutraal geformuleerd, zonder persoonlijk perspectief. D01 en D02 blijven afgevinkt; D03 en implementatietaken blijven open.

## 18 november 2026 — Goedkeuring beperkte lokale B01-proef

De SDK-inventarisatie is doorgegeven: 9.0.319 en 10.0.400 zijn geïnstalleerd. Een aanvullende controle vanuit de backendmap meldde .NET 10 als geselecteerde versie. Deze meldingen komen uit de handmatig uitgevoerde terminalcontroles; er is nog geen project gebouwd.

Voor de eerste proef is één ASP.NET Core Web API-project op .NET 10 gekozen, onder `backend/NetUnify.Api/`. HTTP-afhandeling komt in een JobsController, fictieve gegevens en sortering in een JobService en antwoordmodellen in Contracts. Het jobs-antwoord, de lege lijst en het onderscheid tussen onbekende en beschikbare tellingen zijn besproken en akkoord. De volledige beschrijving staat in [B01: lokale jobsproef](docs/b01-jobsproef.md); de JSON-afspraken staan in het [API-contract](../docs/api-contract.md).

Er is expliciet toestemming gegeven om deze beperkte lokale proef te bouwen terwijl D03 en frontendafstemming nog openstaan. De proef bevat alleen fictieve jobs, zonder database, bronimport, echte jobverwerking of geïmplementeerde rolbeveiliging. Deze toestemming bevestigt geen afgeronde volledige docent- of gezamenlijke frontendreview. D03 en B01 blijven als totale taken open.

De documentatie is bijgewerkt met uitleg voor nieuwe lezers en met onderscheid tussen gecontroleerde feiten, huidige ontwerpafspraken, voorstellen, open vragen en nog te bouwen gedrag. Ontwerpkeuzes mogen tijdens de ontwikkeling worden herzien; reden, gevolgen en eventuele wijzigingen aan API-afspraken moeten dan worden bijgewerkt. De historische voortgang blijft als momentopname behouden.

Er zijn bij deze stap alleen documenten aangepast. Het API-project, endpoint en tests zijn nog niet aangemaakt. De volgende uitvoerstap is het lege API-project voorbereiden en vervolgens build en lokale start controleren, steeds in kleine stappen.

## 24 november 2026 — Lokale B01-jobsproef gecontroleerd

De lokale ASP.NET Core Web API op .NET 10 is gebouwd. JobsController, JobService, JobDto, JobCountsDto en JobsResponseDto zijn toegevoegd en de service is met AddScoped geregistreerd. De klasse JobsController staat in Controllers/JobController.cs. De bestaande WeatherForecast-voorbeeldbestanden zijn aanwezig.

De laptopcontrole trof SDK 8.0.428, 9.0.319 en 10.0.400 aan; 10.0.400 werd geselecteerd. De ontwikkelaar bevestigde build, lokale start op http://localhost:5216 en het WeatherForecast-antwoord. Daarna zijn de drie fictieve jobs met het afgesproken antwoordobject en HTTP 200 gecontroleerd.

De herzienbare typekeuzes zijn Guid voor jobId, DateTimeOffset in UTC voor submittedAt, string voor operator/dataset/status en long voor tellingen. Counts is een optioneel JobCountsDto. Het antwoord gebruikt IReadOnlyList<JobDto> en een optionele tekstcursor. Bij gelijke submittedAt is jobId oplopend gekozen om de volgorde vast te maken. De gecontroleerde volgorde is …002, …003, …001. De jobs-API is hiermee de huidige lokale contractbasis; gezamenlijke frontendafstemming volgt.

De JSON-controle bevestigt counts null bij de wachtende job, 0/0/0 bij de fictieve afgeronde lege verwerking en 23/21/2 bij de andere afgeronde job. De balans 23 = 21 + 2 sluit. Deze waarden zijn demonstratiegegevens. Op 24 november bevestigde de ontwikkelaar ook de tijdelijk lege lijst met HTTP 200. Daarna zijn de fictieve jobs en sortering hersteld en opnieuw gecontroleerd.

De controles zijn handmatig door de ontwikkelaar uitgevoerd en in de chat gemeld. Voor deze documentatie-update is de actuele broncode gelezen. De twee B01-subtaken voor project/build/start en jobs-antwoord zijn afgevinkt. De readmes, proefbeschrijving, architectuur en gedeelde scope en het API-contract zijn bijgewerkt. Historische logregels behouden hun toenmalige stand.

B01 blijft open voor frontendafstemming en daadwerkelijke frontendkoppeling. D03 blijft open voor de volledige review. De volgende stap is de relevante D03-reviewpunten behandelen voor verdere bronimport. Er zijn nog geen automatische tests, bronimport, database, echte jobuitvoering of rolbeveiliging aangetoond. De casusgrens blijft geen KLIC en geen informatie voor graafveiligheid.

## 24 november 2026 — Lokale B02-proef en geometriekeuzes gecontroleerd

Na de B01-proef zijn RD New (EPSG:28992) als intern CRS, MultiLineString en NetTopologySuite voor geometrieverwerking besproken en goedgekeurd. Voor kaartuitvoer is een getransformeerde kopie afgesproken; ETRS89 wordt voor visualisatie gelijkgesteld aan WGS84. De ontwikkelaar controleerde in de NSGI-tool RD [210650,467800] met als ETRS89-resultaat breedte 52.195506749 en lengte 6.201141586 graden. De toekomstige uitvoervolgorde is [6.201141586,52.195506749]. Dit bevestigt het referentieresultaat; de eigen transformatie is nog te bouwen en te testen.

De ontwikkelaar heeft vervolgens stapsgewijs de lokale Liander-proef uitgevoerd. NetTopologySuite 2.6.0, het Asset-model, LianderConnector, geometrie- en assetmapper, ImportResult met QuarantineRecord en LianderImportProcessor zijn toegevoegd. De connector is geregistreerd met AddHttpClient. De vaste D02-bbox gebruikt intersects en volledige geometrie. De ontwikkelroute /dev/liander/sample is alleen in Development beschikbaar.

De live controle gaf 23 bronrecords, 23 MultiLineStrings in RD, 23 unieke bron-ID's en asset-ID's en de afgesproken mappingwaarden. De processor keurt ontbrekende/ongeldige ID's, alle dubbele ID-voorkomens en onbruikbare lijnstructuren af. Mappingversie liander-lv-v1 is opgenomen in het importresultaat en het lokale controleantwoord. De laatste teruggekoppelde uitkomst was 23 gelezen, 23 geaccepteerd, 0 in quarantaine, countsBalance true en errors []. Het controle-endpoint gebruikt een vast fictief job-ID en bewaart het resultaat in geheugen.

Het xUnit-project NetUnify.Api.Tests bevat 15 vaste tests. De ontwikkelaar bevestigde 15 geslaagd, 0 mislukt en 0 overgeslagen. De tests dekken mapping, padvolgorde, onbekende optionele waarden, ID-afkeur, lijnstructuurafkeur, duplicaatvoorrang op geometrieafkeur, lege selectie, sluitende tellingen, mappingversie en behoud van een 300 meter lange lijn buiten de selectiegrens. De tests voeren geen live bronquery uit en bewijzen de serverselectie met intersects niet onafhankelijk.

Voor deze documentatie-update zijn de actuele implementatie en tests gelezen. De testuitvoering en live antwoorden zijn door de ontwikkelaar uitgevoerd en teruggekoppeld; ze zijn voor deze tekstupdate niet opnieuw uitgevoerd. B02 is afgevinkt volgens de bestaande criteria voor de lokale vaste RD-selectie. B01 blijft open voor frontendintegratie en D03 voor de volledige review.

De readmes, TODO, het datasheet en de architectuur zijn bijgewerkt. De volgende stap is de WGS84-transformatie uitwerken en tegen het NSGI-referentiepunt testen, inclusief een gekozen tolerantie. Paginering, CRS-metadata-controle in de connector, databaseopslag, duurzame jobuitvoering, snapshots, herstel, export en beveiliging zijn vervolgwerk. Historische logregels behouden hun toenmalige stand. De casusgrens blijft geen KLIC en geen informatie voor graafveiligheid.

## 26 november 2026 — RD-naar-WGS84-transformer en documentatiecontrole

Werkstroom: backend. Taken: WGS84-vervolg op B02, transformatiekeuze binnen D03 en documentatieonderhoud onder I03. De repo is op de huidige pc aangetroffen onder `C:\xampp\htdocs\Educom\Cases\NetUnify`. SDK 9.0.319 en 10.0.400 zijn aanwezig; vanuit de repo wordt 10.0.400 geselecteerd. De nieuwe gegevens- en bestandsoverzichten en de eerder beschreven Liander-bestanden zijn lokaal aanwezig.

ProjNET 2.1.0 en `Mapping/RdToWgs84Transformer.cs` zijn toegevoegd. De transformer maakt met een RD-WKT-definitie en een zevenparameter-datumtransformatie een nieuwe MultiLineString met SRID 4326, lengtegraad vóór breedtegraad. De interne RD-geometrie blijft behouden. De benadering is bedoeld voor visualisatie en is geen volledige RDNAPTRANS-implementatie.

De ontwikkelaar bevestigde drie transformatietests: het NSGI-punt en behoud van de oorspronkelijke lijn, meerdere paden met puntaantallen en richtingcontroles, en afkeur van een verkeerd invoer-SRID. Voor RD [210650,467800] is uitvoer [6.201141413686673,52.19550675508516] teruggekoppeld. Het verschil met de vastgelegde referentie is respectievelijk -1.723133271624988E-07 en 6.085159043323074E-09 graad. Beide vallen binnen de voorlopige tolerantie van 0.00001 graad per as. Dit bewijst geen gebiedsbrede nauwkeurigheid.

De tijdelijke diagnostische Assert.Fail is verwijderd. De ontwikkelaar bevestigde daarna 18 geslaagde tests, 0 mislukt en 0 overgeslagen. De actuele implementatie, configuratie, projectbestanden, tests en documentatie zijn voor deze update gelezen. Tests, lokale HTTP-routes en de live bronquery zijn tijdens deze documentatiecontrole niet opnieuw uitgevoerd. De API roept de transformer nog niet aan; GeoJSON-uitvoer is niet gebouwd.

De readmes, TODO, het datasheet, de architectuur, de bestands- en gegevensoverzichten zijn bijgewerkt. De B01-beschrijving verduidelijkt dat de automatische tests Liander en transformatie betreffen; het API-contract bevat een gecorrigeerde interne tekstverwijzing. Historische logregels blijven momentopnamen. D03, B01 en I03 blijven als volledige taken open. Alleen de gecontroleerde afzonderlijke transformatiesubtaak is afgevinkt. De code is bij deze documentatie-update niet gewijzigd en er zijn geen Git-commando's uitgevoerd.

Voorstel voor de volgende stap: de getransformeerde uitvoerkopie via een Development-controleroute inspecteren en daarna GeoJSON-uitvoer uitwerken. Verdere nauwkeurigheidscontrole, paginering, CRS-metadata-controle, opslag, duurzame jobs en frontendafstemming blijven vervolgwerk. De casusgrens blijft geen KLIC en geen informatie voor graafveiligheid.

## 26 november 2026 — GeoJSON-mapper en Development-routes gecontroleerd

Werkstroom: backend. Taken: lokaal GeoJSON-vervolg op B02, relevante D03-uitwerking en documentatieonderhoud onder I03. De ontwikkelaar heeft de transformer aangesloten op /dev/liander/sample en de GeoJSON-opbouw verplaatst naar Mapping/AssetGeoJsonMapper.cs. De sample-route toont nu naast de tellingen maximaal één RD/WGS84-coördinatenvoorbeeld en een GeoJSON-collectie. De nieuwe /dev/liander/geojson-route levert rechtstreeks een FeatureCollection met application/geo+json. Beide routes staan binnen de Development-controle.

De ontwikkelaar bevestigde bij de sample-route 23 geaccepteerde assets, 23 features, CountsMatch true en uitsluitend MultiLineStrings. Voor de afzonderlijke GeoJSON-route zijn HTTP 200, application/geo+json en na expliciete tekstomzetting een FeatureCollection met 23 features teruggekoppeld. Het oorspronkelijke PowerShell-inhoudstype is niet bevestigd. Iedere route doet een nieuwe bronaanroep en gebruikt het vaste voorbeeld-job-ID; asset-ID's worden per verwerking opnieuw gegenereerd.

Twee vaste tests zijn toegevoegd in NetUnify.Api.Tests/AssetGeoJsonMapperTest.cs, met klasse AssetGeoJsonMapperTests. Ze controleren de lege collectie en een geserialiseerde feature met bronproperties, asset-ID, padstructuur, referentiepunt en behoud van RD-geometrie. De ontwikkelaar bevestigde na de nieuwe route 20 geslaagde tests, 0 mislukt en 0 overgeslagen. De routes zijn handmatig gecontroleerd; automatische HTTP-integratietests zijn niet toegevoegd.

Program.cs, de GeoJSON-mapper en de mappertests zijn voor deze documentatie-update gelezen. De readmes, TODO, architectuur, het datasheet, de bestands- en gegevensoverzichten en de B01-testbeschrijving zijn bijgewerkt. Tests en live bronaanroepen zijn tijdens deze documentatie-update niet opnieuw uitgevoerd. Er is alleen documentatie gewijzigd; er zijn geen Git-commando's uitgevoerd.

De lokale GeoJSON-subtaak is als gecontroleerd vastgelegd. D03, B01 en I03 blijven als volledige taken open. Het publieke assets-endpoint, frontendkoppeling, ruimere nauwkeurigheidscontrole, CRS-metadata-controle, opslag en duurzame exports volgen later. Voorstel voor de volgende kleine stap: de bron-CRS-metadata valideren. De casusgrens blijft geen KLIC en geen informatie voor graafveiligheid.

## 26 november 2026 - Connector-CRS-controle en 34 tests bevestigd

Werkstroom: backend. Taken: CRS-vervolg onder B02 en documentatieonderhoud onder I03. De ontwikkelaar controleerde het live bronantwoord met dezelfde query als LianderConnector: wkid en latestWkid zijn beide 28992; geometryType is esriGeometryPolyline. De SDK-inventarisatie op deze computer bevestigde daarnaast SDK 8.0.428, 9.0.319 en 10.0.400, met 10.0.400 geselecteerd.

De ontwikkelaar voegde in LianderConnector de controle toe op spatialReference.wkid 28992 en op latestWkid 28992 indien aanwezig, voor het uitlezen van features. Ontbrekende, ongeldige of afwijkende metadata stopt de volledige aanroep. De build is door de ontwikkelaar bevestigd. LianderConnectorTests.cs bevat twee geldige en twaalf ongeldige scenario's met vaste HTTP-antwoorden. De ontwikkelaar bevestigde daarna 34 geslaagde tests: 15 verwerking, 3 transformatie, 2 GeoJSON-mapper en 14 connector-CRS-testgevallen.

De actuele connector en testcode zijn voor deze documentatie-update gelezen. De live Development-routes zijn na de wijziging nog niet opnieuw gecontroleerd. De readmes, TODO, het datasheet, de architectuur, de bestands- en gegevensoverzichten en de B01-testbeschrijving zijn bijgewerkt. D03, B01 en I03 blijven open; alleen de CRS-subtaak is als gecontroleerd afgevinkt. Historische voortgangsregels behouden hun toenmalige stand. Tijdens deze documentatie-update zijn geen applicatiecode of tests gewijzigd en geen Git-commando's uitgevoerd. Tests zijn niet door de assistent opnieuw uitgevoerd.

Voorstel voor de volgende kleine stap: de live /dev/liander/sample-route opnieuw controleren met de gewijzigde connector. De casusgrens blijft geen KLIC en geen informatie voor graafveiligheid.

## 26 november 2026 - Live sample na CRS-wijziging bevestigd

Werkstroom: backend. Taken: live controle onder B02 en documentatieonderhoud onder I03. De ontwikkelaar bevestigde na de connectorwijziging via /dev/liander/sample mappingVersion liander-lv-v1, 23 gelezen, 23 geaccepteerd, 0 in quarantaine, countsBalance true en errors []. De live sample-subtaak is daarmee afgevinkt. De teruggekoppelde selectie bevat geen afzonderlijke GeoJSON-controle.

De readmes, TODO, architectuur, bestands- en gegevensoverzichten en het datasheet zijn bijgewerkt. De eerdere logregels behouden hun toenmalige stand. Er zijn alleen documenten gewijzigd; geen applicatiecode, tests of Git-commando's. Tests en bronaanroepen zijn niet door de assistent opnieuw uitgevoerd. D03, B01 en I03 blijven open. Voorstel voor de volgende kleine stap: de afzonderlijke /dev/liander/geojson-route opnieuw controleren na de CRS-wijziging. Geen KLIC en geen informatie voor graafveiligheid.

## 26 november 2026 - Live GeoJSON na CRS-wijziging bevestigd

Werkstroom: backend. Taken: laatste live controle van het CRS-vervolg onder B02 en documentatieonderhoud onder I03. De ontwikkelaar bevestigde voor /dev/liander/geojson HTTP 200, application/geo+json, FeatureCollection en 23 features. De betreffende TODO-subtaak is afgevinkt. Samen met de eerder herhaalde sample-controle en 34 geslaagde tests is het afgebakende CRS-vervolg afgerond.

De readmes, TODO, architectuur, bestands- en gegevensoverzichten en het datasheet zijn bijgewerkt. Er zijn alleen documenten gewijzigd. Applicatiecode en tests zijn niet gewijzigd; er zijn geen Git-commando's uitgevoerd. De controles zijn door de ontwikkelaar uitgevoerd en teruggekoppeld; tests en live aanroepen zijn niet door de assistent herhaald. Historische logregels behouden hun toenmalige stand. D03, B01 en I03 blijven open, evenals paginering, opslag, duurzame jobs, het publieke assets-endpoint en de overige vastgelegde vervolgpunten. Geen KLIC en geen informatie voor graafveiligheid.

## 4 december 2026 — B02-codepakket voor resterende foutpaden

Werkstroom: backend, B02 en I03-documentatie. De actuele repo is gelezen zonder Git-commando's. De ontwikkelaar bevestigde 35 geslaagde tests na de afgekapt-antwoordtest. In een geïsoleerde kopie zijn zeven aanvullende connectorgevallen toegevoegd en is de volledige suite uitgevoerd: 42 geslaagd, 0 mislukt, 0 overgeslagen. De gewijzigde bestanden zijn als apart B02-pakket voorbereid. De daadwerkelijke repo is bij het voorbereiden van dit pakket niet gewijzigd. Controle in de eigen checkout volgt vóór de commit. De documentatie maakt de beperkte B02-scope en het ontbreken van paginering expliciet.

## 7 december 2026 — B03 stapsgewijs afgerond

Enexis en Stedin zijn met eigen connectors, mappers en processors aangesloten op hetzelfde Asset-model. Enexis gebruikt een vaste RD-bbox en normaliseert spanningseenheden. Stedin leest de eerste drie actieve lokale shapefile-records, valideert RD/UTF-8-metadata en gebruikt fysieke recordnummers plus oorspronkelijke Id, binnen een hash van de vijf broncomponenten. Beide bronnen hebben een sample- en GeoJSON-route binnen Development.

De ontwikkelaar bevestigde achtereenvolgens 60, 92, 116 en uiteindelijk 144 geslaagde tests. De eindcontrole gaf Liander 23/23/0, Enexis 18/18/0 en Stedin 3/3/0 (gelezen/geaccepteerd/quarantaine), met sluitende tellingen, respectievelijk 23/18/3 GeoJSON-features en de juiste operator. De afzonderlijke Enexis- en Stedin-GeoJSON-controles gaven HTTP 200, application/geo+json en MultiLineString. De Stedin-snapshot-ID was bij herhaling gelijk.

B03 is afgevinkt voor deze beperkte selecties. Documentatie is bijgewerkt; deze documentatiestap voerde de tests of live queries niet opnieuw uit. B04, volledige D03-review, frontendintegratie, publieke assets-API, opslag en beveiliging blijven open. De [B03-afronding](docs/b03-drie-bronnen.md) bevat bewijs en grenzen. Geen KLIC en geen informatie voor graafveiligheid.

## 8 december 2026 — Eerste B04-jobmodel gecontroleerd

ImportJob en ImportJobStatus zijn toegevoegd. Nieuwe jobs krijgen een eigen ID en beginnen als Queued. Start registreert een UTC-starttijd en verandert de status naar Running. Een tweede start en een start vóór de aanmaaktijd worden geweigerd zonder de bestaande toestand te wijzigen. Deze bewaking betreft één jobobject; duurzame claims tussen workers zijn nog niet gebouwd.

De ontwikkelaar bevestigde de build en 154 geslaagde tests, waaronder 10 nieuwe jobmodelgevallen. De assistent heeft het model en de testcode gelezen, maar de build en tests niet opnieuw uitgevoerd. Het fictieve jobs-endpoint en de bronroutes blijven onafhankelijk van dit model. Duurzame opslag, jobclaims, begrensde workers, annulering, retry, export en audit blijven vervolgwerk. B04 blijft als geheel open.

Het eerste jobmodel is als afzonderlijke B04-subtaak afgevinkt. Bij deze documentatie-update zijn geen applicatiecode of tests gewijzigd en geen Git-commando's uitgevoerd. De ontwikkelaar meldde dat de B04-wijzigingen op develop zijn gemaakt en bestemd zijn voor features/b04; de branchwissel en commit zijn nog niet bevestigd.

## 8 december 2026 — B04: succesvol afronden gecontroleerd

ImportJob ondersteunt nu Succeeded en FinishedAt. Succeed staat alleen een overgang vanuit Running toe, rekent de eindtijd om naar UTC en weigert een eindtijd vóór de starttijd. Gelijke start- en eindtijd zijn toegestaan. Ongeldige acties behouden de bestaande toestand; een geslaagde job kan niet opnieuw worden gestart of afgerond.

Vijf aanvullende tests controleren deze overgangen, UTC-opslag, tijdgrenzen en behoud van toestand na afkeur. De ontwikkelaar bevestigde geslaagde build en testuitvoering. De eerdere suite telde 154 bevestigde geslaagde tests; met deze vijf gevallen is het verwachte totaal 159, maar de exacte telling is bij deze bevestiging niet afzonderlijk teruggekoppeld. De assistent heeft code en tests gelezen en deze controles niet opnieuw uitgevoerd.

De eerdere branchkwestie is opgelost: lokale metadata bevestigde features/b04 met de eerste jobmodelcommit 471eb30, terwijl develop op B03-commit c7f9e6c bleef. De commit van deze tweede subtaak is nog niet bevestigd. B04 blijft als geheel open. Deze update wijzigt uitsluitend documentatie; er zijn geen Git-commando's uitgevoerd.

## 8 december 2026 — B04: mislukt afsluiten gecontroleerd

ImportJob ondersteunt nu Failed. Fail sluit alleen een lopende job af, bewaart FinishedAt in UTC en weigert een eindtijd vóór de starttijd. Gelijke start- en eindtijd zijn toegestaan. Een wachtende of reeds afgesloten job kan niet als mislukt worden afgesloten; een mislukte job kan niet opnieuw starten of alsnog succesvol eindigen.

Vijf aanvullende tests controleren de overgang, UTC-opslag, tijdgrenzen en behoud van toestand bij geweigerde acties. De ontwikkelaar bevestigde de build en 164 geslaagde tests voor de volledige suite. De assistent heeft model en testcode gelezen, maar de build en tests niet opnieuw uitgevoerd.

Deze derde B04-subtaak is afzonderlijk afgevinkt. B04 blijft als geheel open: annulering, retry, begrensde uitvoering, duurzame opslag, export en audit volgen later. Het jobmodel voert nog geen bronverwerking uit. De commit van deze subtaak is nog niet bevestigd. Bij deze documentatie-update zijn geen applicatiecode of tests gewijzigd en geen Git-commando's uitgevoerd.

## 8 december 2026 — B04: annulering in het jobmodel gecontroleerd

ImportJob ondersteunt nu Cancelled. Cancel registreert voltooide annulering vanuit Queued of Running. FinishedAt wordt in UTC opgeslagen en mag niet vóór SubmittedAt respectievelijk StartedAt liggen. StartedAt blijft behouden, ook wanneer deze null is bij een nooit gestarte job. Afgesloten jobs weigeren verdere overgangen.

Acht aanvullende testgevallen controleren beide toegestane beginstatussen, UTC, tijdgrenzen en behoud van toestand na afkeur. De ontwikkelaar bevestigde geslaagde build en testuitvoering. Na de eerder expliciet bevestigde 164 geslaagde tests is het verwachte totaal 172; de exacte telling is voor deze stap niet afzonderlijk teruggekoppeld. De assistent heeft de toegevoegde methode en testdeclaraties gelezen en geen build of tests uitgevoerd.

Cancel onderbreekt zelf geen verwerking. Een toekomstige worker mag een lopende job pas Cancelled maken nadat de verwerking is gestopt. Een annuleringsverzoek, doorgifte van CancellationToken, begrensde uitvoering, duurzame claims en opslag, retry, export en audit blijven vervolgwerk. B04 blijft als geheel open. De commit van deze subtaak is nog niet bevestigd.

Tussendoor bevestigde de ontwikkelaar dat het verwijderen van de reeds gemergede B01- en B03-branches op GitHub is gelukt. Deze opruiming is niet door de assistent uitgevoerd of live geverifieerd. Bij deze documentatie-update zijn geen applicatiecode of tests gewijzigd en geen Git-commando's uitgevoerd.

## 8 december 2026 — B04: retry in het jobmodel gecontroleerd

CreateRetry is toegevoegd met een alleen bij initialisatie instelbare RetryOf. Alleen Failed en Cancelled mogen een nieuwe poging opleveren. De nieuwe poging krijgt een eigen job-ID, begint als Queued en neemt operator en dataset over. SubmittedAt wordt UTC en mag niet vóór FinishedAt van de vorige poging liggen. Start- en eindtijd van de nieuwe poging zijn null. De vorige poging blijft ongewijzigd; RetryOf verwijst bij een keten naar de direct voorafgaande poging.

Tien aanvullende testgevallen controleren toegestane en geweigerde statussen, annulering met en zonder start, UTC, tijdgrenzen, nieuwe ID's, brongegevens, behoud van de vorige poging en de retryketen. De ontwikkelaar bevestigde geslaagde build en testuitvoering. Het verwachte totaal na de eerdere 164 tests, acht annuleringsgevallen en tien retrygevallen is 182; de exacte telling is bij deze bevestiging niet afzonderlijk teruggekoppeld. De assistent heeft methode en testcode gelezen, maar de build en tests niet opnieuw uitgevoerd.

Dit maakt een nieuw jobobject; inplanning, daadwerkelijke uitvoering, begrenzing, duurzame claims en opslag, bescherming tegen dubbele retry-aanvragen, export en audit blijven vervolgwerk. B04 blijft als geheel open. De commit van deze afzonderlijke subtaak is nog niet bevestigd. Alleen TODO en voortganglog zijn bij deze documentatiestap gewijzigd; geen applicatiecode, tests of Git-commando's.

## 8 december 2026 — B04: lokale jobopslag gecontroleerd

InMemoryImportJobStore is toegevoegd onder Storage. TryAdd weigert null en voegt een job alleen toe wanneer diens job-ID nog ontbreekt. GetById retourneert hetzelfde opgeslagen jobobject of null bij een onbekende ID. ConcurrentDictionary beschermt de verzameling bij gelijktijdig toevoegen en opzoeken; dit beschermt geen statuswijzigingen op de jobobjecten en implementeert geen workerclaims.

Vijf tests controleren toevoegen en ophalen, dubbele toevoegingen, onbekende ID's, null-invoer, afzonderlijke jobs en 32 gelijktijdige toevoegingen van dezelfde job, waarvan precies één mag slagen. De ontwikkelaar bevestigde de build en expliciet 187 geslaagde tests voor de volledige suite. De assistent heeft opslagklasse en tests gelezen en deze controles niet opnieuw uitgevoerd.

De opslag is nog niet geregistreerd of gekoppeld aan routes en services. Gegevens bestaan alleen zolang de opslaginstantie bestaat; deze stap biedt geen herstartbestendigheid, database, capaciteitsgrens of bescherming tegen dubbele verwerking door workers. Aansluiting op de applicatie en de verdere B04-onderdelen volgen later. B04 blijft als geheel open. De commit van deze afzonderlijke subtaak is nog niet bevestigd. Deze documentatiestap wijzigt alleen TODO en voortganglog; geen applicatiecode, tests of Git-commando's.

## 8 december 2026 — B04: gedeelde jobopslag geregistreerd

Program.cs registreert InMemoryImportJobStore met AddSingleton vóór builder.Build. Hierdoor kunnen toekomstige afnemers binnen dezelfde applicatie dezelfde opslaginstantie via dependency injection opvragen. De registratie is nog niet gekoppeld aan een jobservice, route of worker; daadwerkelijk gebruik volgt in een volgende stap.

De ontwikkelaar bevestigde geslaagde build en testuitvoering na de registratie. Er zijn geen nieuwe testgevallen toegevoegd; het verwachte totaal blijft de eerder bevestigde 187 tests. De assistent heeft de registratieregel gelezen en build en tests niet opnieuw uitgevoerd. De singleton beschermt geen jobstatusovergangen, bewaart niets bij herstart en deelt geen gegevens tussen afzonderlijke processen of Azure-instanties.

De registratie is als afzonderlijke B04-subtaak afgevinkt. B04 blijft als geheel open. De commit van deze subtaak is nog niet bevestigd. Bij deze documentatie-update zijn alleen TODO en voortganglog gewijzigd, zonder applicatiecode, tests of Git-commando's.

## 8 december 2026 — B04: jobservice gecontroleerd

ImportJobService is toegevoegd en met AddScoped geregistreerd in Program.cs. Create maakt een ImportJob aan, bewaart deze via InMemoryImportJobStore en retourneert de opgeslagen job. GetById retourneert de gevonden job of null. De singletonopslag kan door verschillende service-instanties worden gebruikt. Twee Create-aanroepen met dezelfde invoer leveren afzonderlijke jobs; bescherming tegen dubbele aanvragen is nog niet gebouwd.

Zes servicetests controleren een ontbrekende opslagdependency, aanmaken en terugvinden, onbekende ID's, delen van een opslaginstantie tussen services, afzonderlijke aanvragen en behoud van een bestaande job na ongeldige invoer. De ontwikkelaar bevestigde geslaagde build en testuitvoering. Na de eerder bevestigde 187 tests is het verwachte totaal 193; de exacte telling is bij deze bevestiging niet afzonderlijk teruggekoppeld. De assistent heeft service, tests en registratie gelezen en deze controles niet opnieuw uitgevoerd. De tests construeren de services zelf en controleren de registratie in Program.cs niet afzonderlijk.

Routes en workers gebruiken ImportJobService nog niet. De service plant geen verwerking in en biedt geen duurzame opslag, claims of uitvoeringsgaranties. B04 blijft als geheel open. De commit van deze afzonderlijke subtaak is nog niet bevestigd. Alleen TODO en voortganglog zijn bij deze documentatiestap gewijzigd; geen applicatiecode, tests of Git-commando's.

## 8 december 2026 — B04: Development-jobroutes handmatig gecontroleerd

Program.cs biedt binnen het Development-blok POST /dev/jobs/sample en GET /dev/jobs/{jobId:guid}. POST maakt via ImportJobService een Liander-job voor Liander_Open_Data_Elektra/112 aan met de huidige UTC-tijd en retourneert 201 Created, job-ID, status en een Location naar de ophaalroute. GET retourneert de gevonden jobgegevens of 404 voor een onbekend ID.

De ontwikkelaar bevestigde de build en voerde de HTTP-proef uit. Aanmaken gaf 201 en een Location met hetzelfde job-ID. Ophalen in een volgend verzoek werkte: SameJobId true, status queued, operator Liander en de juiste dataset. SubmittedAt was 2026-12-08T13:05:38.1848642+00:00; StartedAt, FinishedAt en RetryOf waren null. Het onbekende nul-GUID gaf 404. Dit toont behoud van de job tussen deze verzoeken binnen het draaiende API-proces. De assistent heeft de routes gelezen en geen HTTP-aanroepen of tests uitgevoerd.

Er zijn bij deze stap geen automatische HTTP-integratietests toegevoegd en geen nieuwe volledige testtelling gemeld. De proef start geen bronverwerking; de job blijft Queued. Het publieke fictieve jobs-overzicht is afzonderlijk. Duurzame opslag, workers, claims, begrenzing, herstel, export en audit blijven vervolgwerk. B04 blijft als geheel open. De commit van deze subtaak is nog niet bevestigd. Alleen TODO, voortganglog en backend-README zijn bij deze documentatie-update gewijzigd; geen applicatiecode, tests of Git-commando's.

## 8 december 2026 — B04: eenmalig lokaal claimen gecontroleerd

InMemoryImportJobStore heeft een _stateLock en TryStart. Onder hetzelfde slot worden bestaan en status Queued gecontroleerd en wordt job.Start aangeroepen. Alleen de eerste geldige claim via deze opslaginstantie geeft true; onbekende en niet-wachtende jobs geven false. Een ongeldige starttijd wordt door het model geweigerd voordat de toestand wijzigt. ImportJobService biedt TryStart aan via de gedeelde opslag.

ImportJobClaimTests bevat negen testgevallen voor claimen, UTC-starttijd, onbekende ID, herhaalde claim, tijdafkeur met herstel, de drie eindstatussen, verschillende jobs en 32 claims via twee services met dezelfde opslag. Bij de parallelle test moet precies één claim slagen. De ontwikkelaar bevestigde geslaagde build en testuitvoering. Het verwachte totaal is 202; de exacte telling is voor deze stap niet afzonderlijk gemeld. De assistent heeft opslag, service en tests gelezen en build en tests niet opnieuw uitgevoerd.

Deze claimbescherming geldt alleen voor TryStart-aanroepen via dezelfde opslaginstantie. Jobobjecten blijven rechtstreeks wijzigbaar; die wijzigingen vallen buiten dit slot. Er is nog geen worker, bronuitvoering, capaciteitsgrens, duurzame claim of bescherming tussen processen. De bestaande Development-routes maken en lezen alleen Queued-jobs. B04 blijft als geheel open. De commit van deze afzonderlijke subtaak is nog niet bevestigd. Alleen TODO en voortganglog zijn bij deze documentatie-update gewijzigd; geen applicatiecode, tests of Git-commando's.

## 8 december 2026 — B04: Liander-jobuitvoerder gecontroleerd

LianderJobExecutor is toegevoegd en scoped geregistreerd in Program.cs. ExecuteAsync accepteert alleen Liander / Liander_Open_Data_Elektra/112 en een job met status Running. De bestaande connector en processor worden gebruikt, met job.JobId als verwijzing in ImportResult, assets en quarantaine. De methode controleert de status; het eenmalige claimen moet de toekomstige aanroepende uitvoeringslaag via TryStart verzorgen.

CancellationToken wordt doorgegeven aan de connector en gecontroleerd vóór het ophalen, na het ophalen en na verwerking. De processor is synchroon en merkt annulering tijdens verwerking pas na afloop op. De uitvoerder retourneert alleen het resultaat en bewaart of publiceert dit niet. Ook bij bronfouten en annulering sluit deze klasse de job niet zelf af; dat moet de uitvoeringslaag afhandelen.

LianderJobExecutorTests bevat dertien vaste testgevallen voor ontbrekende dependencies en job, niet-ondersteunde bron, vier ongeldige statussen, job-ID en tellingen bij assets/quarantaine, lege selectie, HTTP-fout en annulering vóór en tijdens de bronaanroep. De testhandler doet geen live bronaanroepen. De ontwikkelaar bevestigde geslaagde build en testuitvoering. Het verwachte totaal is 215; de exacte telling is voor deze stap niet afzonderlijk teruggekoppeld. De assistent heeft uitvoerder, registratie en tests gelezen en deze controles niet opnieuw uitgevoerd.

Routes en workers roepen de uitvoerder nog niet aan; de bestaande job-HTTP-proef levert nog Queued-jobs op. Resultaatopslag, het afsluiten van jobs vanuit de uitvoeringslaag en de overige B04-onderdelen blijven open. De commit van deze afzonderlijke subtaak is nog niet bevestigd. Alleen TODO en voortganglog zijn bij deze documentatie-update gewijzigd; geen applicatiecode, tests of Git-commando's.

## 8 december 2026 — B04: resultaatopslag gecontroleerd en hervatpunt

InMemoryImportJobStore bewaart ImportResult per job-ID. TryComplete vereist een bekende Running-job, niet-lege mappingversie, aanwezige lijsten, niet-negatieve en sluitende tellingen en passende job-ID's in assets en quarantaine. De methode roept Succeed aan en bewaart het resultaat onder hetzelfde _stateLock als TryStart. GetResult leest onder dit slot het opgeslagen resultaat of retourneert null. ImportJobService biedt beide methoden aan.

Zestien nieuwe testgevallen controleren een resultaat met asset en quarantaine, lege verwerking, onbekende job, vier geweigerde statussen, drie ongeldige tellingen, verkeerde jobverwijzingen, tijdafkeur met herstel, dubbele afronding, 32 parallelle afrondingen en null-invoer. Bij parallel afronden mag precies één poging slagen en moet haar resultaat bewaard blijven. De ontwikkelaar bevestigde de build en expliciet 231 geslaagde tests voor de volledige suite. De assistent heeft opslag, service en tests gelezen en geen build of tests opnieuw uitgevoerd.

Deze opslag gebruikt bestaande objectreferenties in geheugen. Rechtstreekse wijzigingen aan modelobjecten of resultaatinhoud vallen buiten de opslagbewaking. Het slot is lokaal aan één opslaginstantie en biedt geen database-transactie, herstartbestendigheid, claim tussen processen of atomaire publicatie van een datasetversie. Routes en workers verbinden de Liander-uitvoerder nog niet met claimen en resultaatopslag; de Development-jobproef blijft Queued-jobs maken en lezen. B04 blijft als geheel open.

De ontwikkelaar wil deze subtaak zelf committen op features/b04 en daarna op 9 december 2026 verdergaan. De commit is nog niet bevestigd. Hervat eerst met kleine opslag-/servicemethoden om jobs bij falen en annulering onder hetzelfde slot af te sluiten. Verbind daarna in een kleine uitvoeringslaag TryStart, LianderJobExecutor en TryComplete, met gecontroleerde fout- en annuleringsafhandeling. Verdere workers, begrenzing, duurzame opslag, retry-inplanning, export en audit blijven open. Voer geen Git-commando's uit; de ontwikkelaar voert code en tests zelf in en uit.

Bij deze documentatie-update zijn alleen backend/TODO.md, backend/voortganglog.md en backend/README.md gewijzigd; geen applicatiecode, tests of Git-commando's.

## 10 december 2026 — D03-bouwbasis en afrondingsopdracht

De ontwikkelaar heeft de assistent opdracht gegeven backend én frontend af te bouwen. De eerdere afzonderlijke frontendwerkstroom en het handmatig overtypen van code zijn vervangen door implementatie, tests en documentatie door de assistent. De ontwikkelaar blijft Git-commando's, branches, commits, pushes en merges zelf uitvoeren. De actieve branch is via het lokale HEAD-bestand gecontroleerd als features/d03-afronding; er zijn geen Git-commando's uitgevoerd.

De assistent heeft vanuit de repo dotnet test backend/NetUnify.Api.Tests/NetUnify.Api.Tests.csproj --no-restore --verbosity minimal uitgevoerd. Beide projecten zijn gebouwd. Uitkomst: 231 geslaagd, 0 mislukt, 0 overgeslagen; vaste bronantwoorden/fixtures en geen live bronaanroepen. Dit is afzonderlijk bewijs naast de op 8 december door de ontwikkelaar bevestigde telling. Applicatiecode en tests zijn bij deze ontwerpstap niet gewijzigd.

Scope, technische opzet, backendarchitectuur en API-contract zijn naar de nieuwe bouwbasis bijgewerkt. Afrondingsplan, Azure-deploymenthandleiding en frontend-README/TODO zijn toegevoegd; root-/backend-README en backend-TODO zijn bijgewerkt. Het ontwerp legt React/TypeScript/Vite met ArcGIS, dezelfde origin, vaste bronprofielen, RD/WGS84, EF Core met lokale SQLite en SQL Server/Azure SQL-target, versievaste paginering, idempotency, claims/leases, annuleringsrace en succespublicatie vast. De concrete implementaties volgen op afzonderlijke branches. Een lokale testprovider bewijst geen SQL Server- of Azure-gedrag.

De ontwikkelaar antwoordde dat het Azure-abonnement nog ontbreekt of het type onbekend is. App Service F1 plus Azure SQL Free is daarom het te verifiëren demoprofiel, geen reeds beschikbaar of kosteloos gegarandeerd account. Geen Always On/24x7-garantie, geen betaalde resources of upgrade zonder toestemming. Key Vault/opslag en quota krijgen een afzonderlijke kostencontrole. Er zijn geen cloudresources aangemaakt of aanmeldingen uitgevoerd. Azure CLI, Docker en SQL-tools zijn niet gevonden via PATH; toegang tot Windows-service-inventaris was beperkt, dus dit is geen bewijs dat nergens SQL-software geïnstalleerd staat.

De vijf Stedin-componenten staan nog in Downloads; data/stedin in de repo ontbreekt. Private plaatsing en herpublicatievoorwaarden blijven open. Dat blokkeert geen vaste-fixturetests, maar wel het afvinken van een ongecontroleerde Stedin-cloudvrijgave. De bronselecties en B03-bewijzen blijven behouden.

D03 is technisch voorbereid, maar de volledige taak blijft open voor externe docent-review en relevante account-/publicatiecontroles. De volgende branch is features/b04-opslag; de bestaande in-memory-adapter wordt niet als duurzame opslag aangemerkt. De commit/merge van deze ontwerpbranch voert de ontwikkelaar later uit en is nog niet bevestigd. De uitgevoerde documentcontrole gaf 12 documenten (4 nieuw), 60 geldige lokale links, 2 geldige JSON-voorbeelden en 8 correct gesloten codeblokken, zonder fouten. SHA-256-controle bevestigde dat alle 48 geïnventariseerde applicatie-, test- en configuratiebestanden ongewijzigd zijn. De baseline is na deze documentwijzigingen niet onnodig herhaald.


## 10 december 2026 — B04-opslag en lokale opleverscope

De ontwikkelaar heeft verduidelijkt dat een werkende lokale demo volstaat. Azure is geen deploymentvereiste meer; een optioneel migratiedocument maakt wel deel uit van de oplevering. De actuele scope, architectuur, API-/frontendauth en branchplanning zijn hierop aangepast: SQLite en lokale Analyst/Admin-accounts met wachtwoordhashing, cookies en CSRF zijn het doel. Lokale beveiliging is nog niet gebouwd. Historische Azure-plannen hierboven blijven historische vermeldingen.

De assistent bouwde EF Core-opslag met SQLite, optionele SQL Server-provider, afzonderlijke initiële migraties en gepinde dotnet-ef-tool. De repository omvat jobs, wachtrijlimiet, actor-/aanvraaggebonden idempotentie, één globale workersleuf, claims/heartbeat/progress, annulering, retry, leaseherstel, snapshots, RD-WKB, quarantaine, veilige audit en atomische datasetpublicatie. Oude Development-routes blijven voorlopig bij de geheugenadapter.

De volledige suite is door de assistent uitgevoerd: **305 geslaagd, 0 mislukt, 1 overgeslagen (306 totaal)**. De oorspronkelijke 231 blijven slagen; 74 nieuwe controles slagen. Eén optionele live SQL Server-providercontracttest is expliciet overgeslagen zonder eigen testserver. Beide migratiemodellen en het SQL Server-idempotente script zijn offline gecontroleerd, geen live SQL Server-bewijs.

Aanvullend door de assistent gecontroleerd: herhaalde SQLite-migratie, teruglezen vanuit een nieuw applicatieproces, echte constraint-rollback, concurrente claims/publicatie en verlopen tokens, klokcontrole na wachten en vóór publicatie. Afzonderlijke migrate/check-processen rapporteren nul open migraties. HTTP-smoke op tijdelijke eigen hosts: bestaande fictieve jobs leesbaar, Development-POST 201, ophalen 200, onbekend 404; beide jobproefroutes in Production 404. Geen live bronaanroepen of Azure-acties uitgevoerd.

Build/test zonder compiler-/analyzerwaarschuwingen. Een kwetsbare transitieve Pkcs-versie is expliciet opgehoogd naar 10.0.13; de daaropvolgende NuGet-audit rapporteerde geen bekende kwetsbare projectafhankelijkheden. Dit is geen algemene veiligheidsgarantie.

[B04-opslag](docs/b04-opslag.md) bevat details en concrete beheercommando's. B04 als geheel blijft open: volgende branch features/b04-uitvoering verbindt de duurzame opslag met de uitvoerders/worker; daarna volgen publieke API, exports, inzichten en frontend. De assistent heeft geen Git-commando's, commits, pushes of merges uitgevoerd.


## 10 december 2026 — B04-uitvoering

Op features/b04-uitvoering heeft de assistent de duurzame repository aangesloten op DurableJobService, ImportWorker, ImportAttemptRunner en één bronuitvoerder voor de drie vastgelegde profielen. De Development-jobproef bewaart/leest nu echte SQLite-jobs en wekt de worker. GET /api/v1/jobs blijft voorlopig fictief. De bestaande bronselecties en B03-identiteiten zijn behouden.

Uitvoering krijgt een jobtime-out van 120 seconden, bron-HTTP-time-out van 30 seconden, heartbeat iedere 20 seconden en controle op opgeslagen annulering iedere seconde. Processors en geometriemapping geven annulering door. De runner wacht op gestopte bronuitvoering voordat de sleuf vrijkomt; time-outs zijn coöperatief. Startup en een lokale herstelronde iedere 30 seconden herstellen verlopen claims en gemiste weksignalen. Die sweep is een bewuste aanscherping van het eerdere uitsluitend-signaalontwerp.

De assistent heeft de volledige suite uitgevoerd: **367 geslaagd, 0 mislukt, 1 overgeslagen (368 totaal)**, zonder compiler-/analyzerwaarschuwingen. De 305 bestaande geslaagde tests blijven slagen; 62 nieuwe uitvoeringsgevallen slagen. De optionele live SQL Server-test is zonder testserver overgeslagen. Testbronnen zijn vaste HTTP-antwoorden en tijdelijke shapefiles; geen live bronaanroepen en geen cloudacties.

Aanvullend bewijs in de suite: twee hosts op dezelfde SQLite-database, annulering vóór/tijdens uitvoering, job-/brontime-out, heartbeat, verlopen token, behoud vorige publicatie bij falen, startup zonder signaal, gemist weksignaal en nieuwe idempotente retry. Echte aparte API-processen controleren herstel van een verlopen claim, duurzame Development-GET na herstart, POST 201/Location, onbekend 404 en routes in Production 404. Bij HTTP-aanmaak stond de worker uit om geen echte Liander-aanroep te doen.

De vijf echte Stedin-componenten zijn nog niet in data/stedin geplaatst. Fixtures bewijzen de uitvoeringsketen, geen opnieuw bevestigde echte 3-recordselectie. De bronnen blijven begrensd en uitsluitend voor analyse/demo; geen KLIC of graafveiligheid.

[B04-uitvoering](docs/b04-uitvoering.md) beschrijft startcommando's, configuratie, garanties en beperkingen. B04 blijft open tot publieke API, exports en auditweergave zijn aangesloten. Volgende branch: features/b04-api-export-audit. De assistent heeft geen Git-commando's, commits, pushes of merges uitgevoerd.


## 10 december 2026 — B04 jobs-API, exports en audit

De assistent heeft op features/b04-api-export-audit de fictieve publieke jobs vervangen door echte opgeslagen jobs. Toegevoegd/gekoppeld: broncatalogus, jobdetail, create 202, cancel/retry, errors/audit, GeoJSON-/CSV-exports, veilige Problem Details en health. De vaste bronprofielen en de eerdere duurzame worker blijven leidend.

Cookie-scheme, Analyst/Admin-policies en CSRF zijn aangesloten. Lokale accounts/login volgen nog in I01: de gewone API geeft zonder sessie nu 401. De uitsluitend in de testhost geregistreerde identiteit wordt niet als gerealiseerde login voorgesteld. De Production-controle zonder testregistratie weigert roleheaders.

Keysetpagina's zijn begrensd en cursors met Data Protection beschermd, maximaal 30 minuten geldig en gebonden aan actor/context/limiet. Persistente sleutels onder data/keys ondersteunen een nieuwe appinstantie. Exports bewaren volledige RD-opslag en gebruiken een WGS84-kopie; CSV is gequote en formuleveilig. Een foutpoging zonder definitieve quarantaine geeft alleen een CSV-header, met de foutcode apart in jobdetail.

De assistent voerde de volledige suite uit: **419 geslaagd, 0 mislukt, 1 overgeslagen (420 totaal)**. 52 nieuwe API-/cursor-/exportcontroles slagen naast de oorspronkelijke 367. De optionele live SQL Server-test blijft zonder testserver overgeslagen. Geen live bronaanroepen of cloudacties. Build/test zonder compiler-/analyzerwaarschuwingen; NuGet-audit meldt geen bekende kwetsbare afhankelijkheden na toevoeging van Microsoft.AspNetCore.Mvc.Testing 10.0.11. NetUnify.sln is toegevoegd voor solution-/entrypointtests.

B04 is afgevinkt voor de beperkte lokale profielen met SQLite. B05-inzichten, frontend en lokale login blijven open. De echte Stedin-bestanden ontbreken nog in data/stedin; fixtures zijn geen opnieuw bevestigde echte selectie. De volgende branch is features/b05-inzichten. De assistent heeft geen Git-commando's, commits, pushes of merges uitgevoerd.

Zie [B04-API](docs/b04-api-export-audit.md), het actuele [API-contract](../docs/api-contract.md) en [afrondingsplan](../docs/afrondingsplan.md).


## 10 december 2026 — B05 assets- en inzichten-API

De assistent heeft op features/b05-inzichten GET /api/v1/assets en GET /api/v1/insights gebouwd. Assets zijn versievast gepagineerd: de eerste pagina legt de gepubliceerde snapshot-ID's vast in de beschermde cursor, gebonden aan actor, limiet, filters en die versievector. Filters: operator, voltageClass, material, WGS84-bbox (gevalideerd, maximaal 0,1 graad per as) en een historische geslaagde jobId. De bbox selecteert volledige opgeslagen lijnen met intersects; alleen een RD-kopie wordt voor dichtheid geknipt.

Inzichten scheiden de kwaliteit van de volledige import (inclusief quarantaine per reden en duplicaatcounters) van aantallen en mix binnen de gefilterde selectie. Onbekend en niet gemeten blijft null met een verklaringscode; noemer nul geeft null. Geometrische bruikbaarheid blijft NOT_MEASURED. Dichtheid gebruikt de vaste RD-bronselectie, met een kaartbbox de doorsnede daarmee; Stedin heeft geen analysegebied en meerdere bronnen krijgen geen gezamenlijke dichtheid.

De assistent voerde de volledige suite uit: **458 geslaagd, 0 mislukt, 1 overgeslagen (459 totaal)**. De 419 bestaande geslaagde tests blijven slagen; 39 nieuwe B05-controles slagen, waaronder een publicatiewissel tussen pagina's, cursorbinding, bbox-grenzen, lege selecties, null/noemer nul en behoud van de opgeslagen RD-geometrie. Build zonder waarschuwingen; NuGet-audit zonder bekende kwetsbare pakketten. In één van vier volledige runs faalde de bestaande B04-test RealConnectorsAndProcessorsPublishTheirProfile (Enexis) in een trage run; dit staat als open punt in de TODO.

Geen live bronaanroepen, geen wijziging van de demodatabase en geen cloudacties. De echte Stedin-bestanden staan nog niet in data/stedin. Zie [B05](docs/b05-inzichten.md). Volgende branch: features/frontend-basis. De assistent heeft geen Git-commando's, commits, pushes of merges uitgevoerd.

## 10 december 2026 — I01 lokale accounts en aanmelden (F02)

De assistent heeft op features/i01-beveiliging lokale accounts gebouwd: tabel LocalUsers met aparte SQLite- en SQL Server-migratie (AddLocalUsers), wachtwoorden als PBKDF2-hash via de PasswordHasher van ASP.NET Core Identity, en login/me/logout. De sessiecookie NetUnify.Session is HttpOnly, SameSite=Strict, Secure buiten Development en geldt 30 minuten zonder verlenging. Iedere aanvraag controleert account, beveiligingsstempel en rol; afmelden, wachtwoord-, rol- en statuswijzigingen beëindigen bestaande sessies, ook gekopieerde cookies. Onjuiste gegevens geven altijd 401 INVALID_CREDENTIALS. Na 5 mislukte pogingen volgt 15 minuten blokkade; per IP-adres 10 loginverzoeken per minuut (429). Accounts ontstaan alleen via --account-action; het wachtwoord komt nooit als argument binnen en er is geen standaardaccount.

De frontend (F02) toont zonder sessie een aanmeldformulier op de plek van de pagina, meldt af in de kop, haalt na iedere identiteitswissel een nieuw CSRF-token op en vraagt opnieuw om aanmelden als de server midden in gebruik 401 geeft.

De assistent voerde uit: backendsuite **489 geslaagd, 0 mislukt, 1 overgeslagen** (31 auth-gevallen, waaronder Analyst 403 en Admin 202 op POST /jobs); 71 Vitest-tests (twee keer), typecheck en build. Daarnaast een echte rooktest met tijdelijke database en sleutelmap in de scratchpad (eigen poorten, worker uit, daarna verwijderd): migrate, accounts via de beheeropdracht, API achter de Vite-proxy en headless Edge met Analyst en Admin. Daarbij zijn twee fouten gevonden en opgelost: het formulier bleef in StrictMode na een mislukte poging op "Bezig" staan, en een via Windows PowerShell 5.1 gepipet wachtwoord kreeg een BOM vooraan (de beheeropdracht leest stdin nu als UTF-8 zonder BOM).

Geen live bronaanroepen, geen import gestart en de demodatabase niet gewijzigd. Wie de bestaande data/netunify.db gebruikt, moet migrate opnieuw uitvoeren en daarna eigen accounts aanmaken. Volgende branch: features/b01-integratie. De assistent heeft geen Git-commando's, commits, pushes of merges uitgevoerd.

## 10 december 2026 — B01-integratie: frontend op dezelfde origin en browsertests (F08)

De assistent heeft op features/b01-integratie de koppeling tussen frontend en echte API gebouwd. De API serveert de gebouwde frontend vanaf dezelfde origin (Http/FrontendHosting.cs): Frontend:DistPath of in Development frontend/dist, SPA-fallback naar index.html behalve onder /api, /health, /dev en /openapi, caching per bestandssoort en beveiligingskoppen met een CSP op iedere response. Het sjabloonendpoint /WeatherForecast met fictieve gegevens is verwijderd.

Voor browsertests is backend/NetUnify.E2EHost toegevoegd: de echte API in Production over HTTPS met een tijdelijke SQLite-database, sleutelmap en twee accounts met per run willekeurige wachtwoorden. Alleen de bronnen zijn vervangen: vaste HTTP-antwoorden voor Liander en Enexis (inclusief een 503 en een hangende aanroep) en een tijdelijk gegenereerde Stedin-shapefile. Dit is geen live broncontrole. In frontend/ draait npm run e2e 13 Playwright-tests in Edge, met axe-core voor WCAG 2.1 A/AA.

De browsertests vonden vier echte gebreken, alle opgelost: de CSP blokkeerde WebAssembly zodat de ArcGIS-kaart buiten Development grijs bleef (nu 'wasm-unsafe-eval', geen JavaScript-eval); een kaart die niet kan starten bleef stil grijs en toont nu een melding; de knoppen "Toon op kaart" hadden een toegankelijke naam zonder de zichtbare tekst (WCAG 2.5.3); en een afgebroken popup werd niet afgevangen.

De assistent voerde uit: vier volledige browserruns achter elkaar met 13 van 13 geslaagd; backendsuite **508 geslaagd, 0 mislukt, 1 overgeslagen** (twee keer; één eerdere run had één niet-reproduceerbare fout in een tijdgevoelige executortest, en onder gelijktijdige browsertestbelasting liep één workertest tegen een time-out); 71 Vitest-tests, typecheck, build, npm audit (0) en de solutionbuild zonder waarschuwingen. Een rooktest in Development met tijdelijke database bevestigde / en /kaart als HTML en de API met 401.

Geen live bronaanroepen, geen import tegen een echte bron en de demodatabase niet gewijzigd. Bekend: één keer brak de browser een download af tijdens de tests; de oorzaak is niet vastgesteld en het kwam in negen latere runs niet terug. Volgende branch: features/i02-ci-demo. De assistent heeft geen Git-commando's, commits, pushes of merges uitgevoerd.

## 10 december 2026 — I02 CI en reproduceerbaar lokaal releaseartifact

Het werk is voortgezet op een andere pc. Daar ontbraken ten opzichte van de eerdere werkomgeving: frontend/node_modules (npm ci uitgevoerd, audit 0), de lokale tool dotnet-ef 10.0.11 (dotnet tool restore), de GitHub CLI (niet nodig) en de privébestanden data/netunify.db en data/keys (de demodatabase en sleutelring staan alleen op de andere machine; niet opnieuw aangemaakt). .NET SDK 10.0.400 met runtime 10.0.11, Node 24.21, npm 12.2.2, Edge, een vertrouwd ontwikkelcertificaat en de vijf Stedin-bestanden waren aanwezig.

De assistent heeft op features/i02-ci-demo gebouwd: global.json (SDK 10.0.400, alleen nieuwere patches); .github/workflows/ci.yml met de jobs backend, frontend, e2e en release op windows-latest (alleen leesrechten, geen geheimen, geen live bronnen; e2e op een eigen runner zodat de tijdgevoelige backendtests niet tegelijk met Playwright draaien); scripts/release.ps1 voor het artifact; scripts/release/netunify.ps1 en LEESMIJ.md als startprofiel en uitleg in het artifact; en scripts/smoke-release.ps1 als rooktest van een artifact. In NetUnify.Api.csproj wordt appsettings.Development.json niet meer gepubliceerd. Applicatiecode, autorisatie, hash-/identiteitsalgoritme en de Pkcs-verhoging naar 10.0.13 zijn ongewijzigd.

Het startprofiel draait in Production over HTTPS (standaard https://localhost:7443) en zet Storage, Api:KeyRingPath, Frontend:DistPath en het Stedin-pad naar een verplichte datamap buiten het artifact. HTTPS is nodig omdat sessie- en CSRF-cookie buiten Development altijd Secure zijn. Accounts ontstaan alleen via de beheeropdracht; een wachtwoord als scriptargument wordt geweigerd. Tijdens het bouwen gevonden en opgelost: een wachtwoord via een pipe bereikte het script niet zonder pipeline-parameter.

Controles door de assistent op deze pc: Release-solutionbuild met waarschuwingen als fout (0 waarschuwingen); backendsuite **508 geslaagd, 0 mislukt, 1 overgeslagen**; 71 Vitest-tests, typecheck en build; npm audit 0; npm run e2e **13 van 13** (daarna, niet tegelijk met de backendsuite); de workflow-YAML geparseerd. Twee keer twee releasebuilds (vóór en na de laatste scriptwijziging; de laatste in artifacts/ en in de scratchpad) gaven per paar voor alle 12.117 bestanden dezelfde SHA-256-hashes; de bronrevisie komt via SourceLink uit de checkout. De rooktest slaagde met een tijdelijke datamap op het gebouwde artifact (31 controles zonder import, 35 met import) en op de uitgepakte zip (35): check en start vóór migrate weigeren, migrate twee keer, twee accounts met willekeurige wachtwoorden, Production over HTTPS met CSP en SPA-routes, /dev en /openapi 404, 401 zonder sessie en met roleheaders, cookievlaggen, Analyst 403 op een import, Admin zonder CSRF 400, een echte Stedin-import uit de lokale bestanden (3 gelezen, 3 geaccepteerd, 0 quarantaine; geen netwerk), harde stop en herstart met behoud van sessie, accounts, job en publicatie, afmelden en de opgeslagen toestand via check.

Niet uitgevoerd: een run op GitHub (de assistent pusht niet; de ontwikkelaar bevestigt de eerste groene run), Liander- en Enexis-imports vanuit het artifact (live bronnen), het verborgen wachtwoordprompt via netunify.ps1 en een browsercontrole van het artifact (de browsertests draaien tegen de E2E-host). De sleutelring wordt zoals voorheen onversleuteld in de datamap bewaard (Data Protection-waarschuwing). De demodatabase is niet gewijzigd. Volgende branch: features/i03-documentatie. De assistent heeft geen Git-commando's, commits, pushes of merges uitgevoerd.

## 10 december 2026 — I03 documentatie: handleiding, bronvermelding, API-contract en Azure-plan

De ontwikkelaar bevestigde de eerste groene CI-run op GitHub (run #1 op features/i02-ci-demo, commit 44fd030: backend, frontend, browsertests en releaseartifact met rooktest geslaagd in 5 min 45 s). I02 is daarom afgevinkt. Bij een eigen test vanuit het artifact zag de ontwikkelaar dat de Enexis-import niet binnen de tijd lukte. De assistent deed daarop bewust drie leesaanvragen naar de Enexis-dienst van de provincie Groningen: de exacte importquery en een aantal-aanvraag gaven binnen 120 en 60 seconden geen antwoord, net als een metadata-aanvraag zonder query; de TCP-verbinding kwam wel tot stand. De bron reageerde op dat moment dus niet. De app deed wat ze moest doen: SOURCE_HTTP_ERROR na 30 seconden en de vorige publicatie bleef staan. Er is geen code gewijzigd; het staat als beperking en probleemoplossing in de handleiding.

Op features/i03-documentatie heeft de assistent docs/handleiding.md geschreven: vereisten, het artifact bouwen of uit CI downloaden met hashcontrole, datamap, migrate, accounts, starten en aanmelden, de schermen, accountbeheer, herstart, back-up en terugzetten, nieuwe versie, configuratie via omgevingsvariabelen (inclusief eigen certificaat), de API met een PowerShell-voorbeeld, bronvermelding, beperkingen, probleemoplossing en een korte verwijzing voor ontwikkelaars. Het API-contract beschrijft nu het gebouwde contract (een verouderde zin dat lokale login nog moest komen is verwijderd). Het Azure-plan gaat uit van het releaseartifact en noemt gedeelde sleutelopslag, TLS door App Service en de beperking van SQLite bij meerdere instanties. De openbare pagina Bronnen en beperkingen toont nu de bronvermelding met links (Liander CC BY 4.0, Enexis via de provincie Groningen, Stedin met de KLIC-disclaimer, OpenStreetMap-bijdragers, ArcGIS Maps SDK); de bestaande componenttest controleert dat. LEESMIJ in het artifact verwijst naar de handleiding.

Controles door de assistent: typecheck en 71 Vitest-tests geslaagd; npm run e2e 13 van 13 (na de frontendwijziging); de handleiding stap voor stap gevolgd vanuit een nieuw gebouwd artifact, uitgepakt uit de zip na hashcontrole, met een lege datamap in de scratchpad: migrate, twee accounts (wachtwoord via een pipe), start, in headless Edge de bronvermelding zonder aanmelding, aanmelden als analist (geen importknop) en afmelden, aanmelden als beheerder (importknop), kaart met ArcGIS-canvas en zonder paginafouten; het API-voorbeeld; set-password terwijl de app draait (oude sessie 401, nieuw wachtwoord werkt); een tweede start op dezelfde poort en een ongeldige Worker-instelling stoppen met een duidelijke melding; een eigen tijdelijk .pfx-certificaat via Kestrel-instellingen wordt geserveerd; back-up volgens de handleiding en starten en aanmelden vanaf die kopie. 121 lokale links en ankers in de bewerkte documenten zijn geldig. De backendcode is niet gewijzigd; de backendsuite is daarom niet opnieuw uitgevoerd (CI doet dat bij de push).

Niet uitgevoerd: het verborgen wachtwoordprompt met echte toetsaanslagen, Liander- en Enexis-imports, een schermlezer en de LEESMIJ-wijziging in een opnieuw gebouwd artifact (alleen tekst). Alle tijdelijke mappen en het testcertificaat zijn verwijderd; data/ en de demodatabase zijn niet aangeraakt. Volgende branch: features/i04-demo. De assistent heeft geen Git-commando's, commits, pushes of merges uitgevoerd.

## 11 december 2026 — I04 demo: draaiboek, voorbereidingsscript en generale repetitie

Werkstroom: backend en frontend, branch features/i04-demo. Gebouwd:

- [docs/demo.md](../docs/demo.md): draaiboek van 5–8 minuten met tijden per scherm, terugvalopties (bron onbereikbaar, annuleren te laat, geen internet, aanmelden mislukt) en een tabel met bewijs per onderdeel. Die tabel scheidt de live demo, de automatische tests met vaste testantwoorden en de gedateerde controle met echte bronnen.
- scripts/demo-voorbereiden.ps1: maakt vanuit het artifact een nieuwe demodatamap aan. Eerst start de app zonder Stedin-bestanden, zodat een echte mislukte Stedin-import (SOURCE_FILES_MISSING) ontstaat. Daarna volgen met de bestanden een geslaagde en een geannuleerde Stedin-import, live Liander- en Enexis-imports, rolcontroles, export- en mappingcontroles en de inzichten. Tot slot schrijft het script een verslag zonder wachtwoorden in de datamap. Het weigert een niet-lege map en een map in de repository of het artifact. Wachtwoorden komen verborgen of als PSCredential binnen en staan alleen in het geheugen. Het script hoort niet in CI.
- De melding over ontbrekende Stedin-bestanden op het overzicht noemde data/stedin, wat in de release niet klopt. De tekst verwijst nu naar de map stedin in de datamap; de componenttest is daarop aangepast.

Controles door de assistent op 11 december 2026, met het artifact van bronrevisie 3efee72 (backendcode sindsdien ongewijzigd), tijdelijke datamappen en eigen accounts met willekeurige wachtwoorden:

- **Voorbereidingsscript:** 40 controles en 0 waarschuwingen in 18 seconden. Liander live 23/23/0 in 4,6 s, Enexis live 18/18/0, Stedin 3/3/0. Het annuleren van de tweede Stedin-import tijdens het lezen publiceerde niets. Analyst 403 op starten, annuleren en opnieuw proberen. GeoJSON- en CSV-aantallen gelijk aan de tellingen, en de mappingversie gelijk in catalogus, job en GeoJSON. Een eerdere run die dag stopte pas bij het schrijven van het verslag (tellingen null bij de mislukte job); dat is opgelost en de run is herhaald. Een extra run met -ZonderLiveBronnen toetste het aangepaste verslag (tellingen van de geannuleerde job gemarkeerd als voorlopig).
- **Browser:** het draaiboek in headless Edge op de voorbereide datamap, gestart met netunify.ps1. De analist ziet de mislukte job zonder beheeracties. Opnieuw proberen gaf een geslaagde, gekoppelde poging. Een live Liander-import via de UI werd geannuleerd. De kaart toonde drie bronnen en Download GeoJSON gaf 18 Enexis-features. Er waren geen paginafouten of CSP-meldingen. De screenshots zijn bekeken.
- **Frontend:** typecheck, 71 Vitest-tests en npm run e2e 13 van 13. De backendsuite is niet opnieuw uitgevoerd, omdat de backendcode niet is gewijzigd.

Live broncontrole op 11 december 2026: Liander en Enexis antwoordden, ook in een eerdere run (Enexis 1,4 s). Op 10 december antwoordde Enexis niet; zie de handleiding.

Daarna testte de ontwikkelaar de demo zelf: alles werkte, maar op het overzicht werden de waarden in de bronkaarten in een te smalle kolom afgebroken. De assistent paste de CSS van de feitenlijsten in kaarten aan (labelkolom hooguit 40%, geen woordbreuk tenzij nodig). Een eerste versie gaf op kleine schermen horizontale overflow op de kaartpagina, door de lange Stedin-datasetnaam. Dat vond npm run e2e; het is opgelost met minmax(0, 1fr). Daarna: screenshots van het overzicht op 1280, 1000 en 390 px zonder horizontale scroll, 71 Vitest-tests en e2e 13 van 13.

Niet uitgevoerd: annuleren met menselijke reactietijd (in de browsercontrole na 0,1 s) en een demonstratie voor publiek. De live selecties gaven geen quarantaine; het quarantainepad is alleen met vaste testantwoorden aangetoond. Tijdelijke datamappen, screenshots en wachtwoorden zijn verwijderd; data/ en de demodatabase zijn niet aangeraakt. Alle geplande featurebranches zijn hiermee gebouwd. Open blijven de demonstratie en de externe review (D03). De assistent heeft geen Git-commando's, commits, pushes of merges uitgevoerd.

## 11 december 2026 — B06 gebiedsimport met echte data

Werkstroom: backend en frontend, branch features/b06-gebiedsimport. Aanleiding: de ontwikkelaar wil met echte data werken in plaats van alleen de samples, lokaal en zonder Azure, met limieten. Afgesproken: een vrij gebied dat de Admin op de kaart kiest, maximaal 25 km² en 5000 lijnen per import. De vaste samples blijven ongewijzigd.

Gebouwd:

- **Profielen en invoer:** liander-lv-gebied, enexis-mv-gebied en stedin-mv-gebied, met dezelfde dataset en mappingversie als de samples. POST /jobs accepteert bij die profielen een WGS84-bbox. De server maakt er een omsluitend RD-kader van (RdArea), weigert meer dan 25 km² (AREA_TOO_LARGE) en slaat het kader op als selectie. De idempotentiehash gebruikt die concrete selectie; het algoritme is ongewijzigd. AREA_REQUIRED en AREA_NOT_ALLOWED bewaken het verschil tussen gebieds- en vaste profielen.
- **Liander en Enexis:** ArcGisAreaQuery telt eerst (returnCountOnly) en weigert boven 5000 met SELECTION_TOO_LARGE, nog vóór er features worden opgehaald. Daarna haalt het pagina's van 1000 op OBJECTID-volgorde op, met een eigen time-out per aanvraag. Komen er toch meer dan 5000 binnen, dan volgt ook SELECTION_TOO_LARGE. CRS-, fout- en transfervlagcontroles gelden per pagina.
- **Stedin:** ReadArea leest het lokale bestand sequentieel (ongeveer 4 s voor 865.225 records) en houdt de echte recordnummers als bron-ID aan. De ruimtelijke index van NTS.IO.Esri 1.2.0 viel af: die liep in een stack overflow.
- **Publicatie en inzichten:** per profiel één huidige publicatie, dus een gebied vervangt het vorige gebied en niet de sample. Bij meer dan één snapshot per netbeheerder melden de inzichten SELECTIONS_MAY_OVERLAP. De assets-limit gaat van 200 naar 1000.
- **Frontend:**
  - Op de kaart staat voor de Admin het paneel "Importeer dit gebied", met een knop per bron. Het paneel toont de geschatte oppervlakte van de huidige uitsnede. Te groot (met 3% marge voor het grotere RD-kader) of buiten Nederland blokkeert de knoppen, met uitleg.
  - De jobspagina toont de gebiedsprofielen niet als keuze, maar verwijst naar de kaart.
  - Bronkaarten, kwaliteitskaarten en dichtheidsrijen tonen "(gebied)"; de selectie heet daar "Gekozen" in plaats van "Vaste".
  - De kaart laadt tot 16 pagina's van 1000.
  - De E2E-testhost beantwoordt tel- en paginavragen met vaste testantwoorden, los van het bestaande draaiboek.
- **Gevonden bij de browsercontrole:**
  - Uitgezoomd meldde het paneel "buiten Nederland" in plaats van "zoom verder in"; de grootte wordt nu eerst gecontroleerd.
  - Bij het laden van de kaart kwam soms een onafgevangen AbortError uit ArcGIS. Oorzaak: lege lagen werden direct weer vervangen terwijl ArcGIS ze nog laadde. Zonder features worden nu geen lagen meer aangemaakt; daarna trad de fout in twee volledige browserruns en drie extra kaartladingen met filters niet meer op.

Controles door de assistent op 11 december 2026:

- **Backend:** **549 geslaagd, 0 mislukt, 1 overgeslagen**, waarvan 41 nieuwe tests. Ze dekken:
  - weigeringen, idempotentie en conflict, Analyst 403 en retry met hetzelfde gebied;
  - telling en paginering (2300 records in drie pagina's), te grote telling na één aanvraag, te veel records over pagina's, ongeldige telling en transfervlag, verkeerd CRS en time-out per aanvraag;
  - een ongeldige opgeslagen selectie (geen bronaanroep) en het Stedin-gebied (leeg, raak en te groot);
  - de dichtheid binnen het gekozen kader en de overlapmelding.
- **Frontend:** typecheck, 78 Vitest-tests en npm run e2e 14 van 14, met een nieuwe browsertest voor een gebiedsimport met vaste testantwoorden. Twee bestaande browsertests zijn aangepast aan de extra profielen en job.
- **Live, vanuit een gebouwd artifact met een tijdelijke datamap** (de demodatabase is niet aangeraakt):

  | Gebied | Resultaat | Duur |
  | --- | --- | --- |
  | Liander Arnhem, ±4 km² | 2660 lijnen | 1,9 s |
  | Enexis Groningen, ±4 km² | 2315 lijnen | 1,5 s |
  | Stedin Utrecht, ±4 km² | 3919 lijnen | 6,7 s |
  | Liander Amsterdam, ±24 km² | mislukt met SELECTION_TOO_LARGE na de telling, niets gepubliceerd | 0,5 s |
  | 64 km² | vooraf geweigerd met 400 AREA_TOO_LARGE | – |

  De eerste drie gaven geen quarantaine.
- **Browser (headless Edge) op die datamap:**
  - De kaart met 8894 echte lijnen laadde in ongeveer 5 s.
  - De UI-import van Stedin (±12,6 km² rond Utrecht) mislukte terecht met SELECTION_TOO_LARGE en een duidelijke melding.
  - Op 600 en 390 px was er geen horizontale scroll.
  - Na de laagcorrectie waren er geen paginafouten.

Beperkingen: in een dichte stad ligt de grens van 5000 lijnen meestal al bij enkele km²; 25 km² haal je alleen in landelijk gebied. Een sample en een gebied van dezelfde netbeheerder kunnen overlappen; de inzichten melden dat, maar ontdubbelen niet. De Stedin-gebiedsimport leest altijd het hele bestand. Er is geen geautomatiseerde live controle in CI; de live cijfers hierboven gelden voor 11 december 2026. Tijdelijke datamappen, het artifact, accounts en screenshots zijn na afloop verwijderd; data/ en de demodatabase zijn niet aangeraakt. De assistent heeft geen Git-commando's, commits, pushes of merges uitgevoerd.