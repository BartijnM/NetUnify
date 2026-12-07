# Technische opzet NetUnify

NetUnify verwerkt open liggingsgegevens van elektriciteitskabels tot één gegevensmodel. Een asset is hierin één kabelobject met geometrie, kenmerken en een verwijzing naar de bron. De webapplicatie moet gebruikers inzicht geven in importopdrachten, gegevenskwaliteit en kabels op een kaart.

Deze opzet beschrijft welke technische onderdelen worden voorzien, waar de verwerking plaatsvindt en hoe de onderdelen samenwerken. **Aanwezig** betekent dat het onderdeel lokaal in de repo staat. **Voorstel** beschrijft het beoogde vervolg. **Nog af te stemmen** betekent dat de keuze nog openstaat. De volledige ontwerp- en frontendreview is niet afgerond.

**Open liggingsdata voor analyse en demonstratie. Geen KLIC en geen informatie voor graafveiligheid.**

## Onderdelen van de oplossing

De oplossing bestaat uit een web-UI in de browser, een backend en beoogde databaseopslag. De web-UI is het gebruikersscherm. De backend verwerkt verzoeken en brongegevens. De API is de HTTP-ingang van die backend: de web-UI vraagt daar gegevens op en dient daar opdrachten in.

| Onderdeel | Technische invulling en verantwoordelijkheid | Stand |
| --- | --- | --- |
| Web-UI | Toont jobs, kwaliteitsinzichten en een ArcGIS-kaart; gebruikt de API | Nog af te stemmen; frontendtechniek en hosting zijn niet vastgesteld |
| API | C# / ASP.NET Core Web API op .NET 10 onder `backend/NetUnify.Api/` | Aanwezig; één applicatie met interne klassen voor de verschillende verantwoordelijkheden |
| Importverwerking | Haalt brondata op, controleert deze en maakt uniforme assets | Aanwezig voor vaste Liander- en Enexis-bboxen en de eerste drie actieve Stedin-records; lokaal gecontroleerd |
| Database | Bewaart assets, importopdrachten, afkeur en gepubliceerde datasetversies | Voorstel: Azure SQL; opslagcode en tabellen zijn nog niet gebouwd |
| Identity en secrets | Regelen gebruikersrechten en toegang tot afgeschermde voorzieningen | Voorstel: Entra ID, managed identity en Key Vault |
| Hosting en pipeline | Draaien de applicatie en automatiseren controles en uitrol | Voorstel: App Service voor de API; gezamenlijke inrichting nog af te stemmen |

De backend heeft één API-project en één afzonderlijk testproject, `backend/NetUnify.Api.Tests/`. Er is lokaal nog geen frontendproject toegevoegd. De huidige klassen zijn onderdelen binnen de backend, geen afzonderlijk gedeployde services.

## Backendindeling en verwerking

De backend wordt opgezet als één ASP.NET Core-applicatie met een verdeling tussen HTTP-afhandeling, verwerking en opslag. Onderstaande indeling is het ontwerp voor de volledige backend vanuit de projectstart. De genoemde klassen zijn voorziene verantwoordelijkheden en voorbeeldnamen; de tabel beschrijft geen implementatievoortgang.

Een service is hier een C#-klasse met een afgebakende taak. `Program.cs` krijgt de verantwoordelijkheid om de applicatie te starten, configuratie te laden, services te registreren en routes en beveiliging aan te sluiten. Binnen `backend/NetUnify.Api/` wordt de volgende indeling voorzien.

| Onderdeel en voorziene klassen | Verantwoordelijkheid |
| --- | --- |
| `Controllers/`: `JobsController`, `AssetsController`, `InsightsController` | Ontvangen verzoeken voor imports, jobstatus, kaartgegevens, kwaliteitsinzichten en exports; geven HTTP-antwoorden terug en laten verwerking aan services over |
| `Contracts/`: verzoek- en antwoordmodellen, zoals `CreateJobRequest`, `JobDto` en `JobsResponseDto` | Leggen de uitgewisselde velden vast volgens het API-contract; een DTO is een uitwisselingsmodel, los van databaseopslag |
| `Services/JobService` | Legt importopdrachten vast, levert voortgang en afkeur en beoordeelt of annuleren of opnieuw proberen is toegestaan |
| `Services/ImportWorker` en `ImportService` | Voeren jobs op de achtergrond uit, kiezen per bron de connector en processor en bewaren status en resultaat; begrenzen gelijktijdige verwerking en ondersteunen annulering en herstel |
| `Connectors/`: `LianderConnector`, `EnexisConnector`, `StedinConnector` | Halen brongegevens op via ArcGIS of shapefile-downloads; bewaken bronfouten, querylimieten en het coördinatenstelsel (CRS) en verzorgen waar nodig paginering |
| `Services/`: een importprocessor per bron | Controleren records en dubbele bron-ID's, gebruiken de mappers en verzamelen geaccepteerde assets, afkeurmeldingen en sluitende tellingen |
| `Mapping/`: asset- en geometriemappers per bron | Vertalen bronvelden en geometrieën naar hetzelfde interne model, met behoud van bronverwijzing en een herkenbare mappingversie |
| `Mapping/RdToWgs84Transformer` en `AssetGeoJsonMapper` | Maken een geometriekopie in het coördinatenstelsel voor kaartweergave en bouwen GeoJSON-antwoorden |
| `Models/`: `ImportJob`, `Asset`, `ImportResult`, `QuarantineRecord`, `DatasetSnapshot` | Beschrijven opdrachten, uniforme kabelgegevens, verwerkingsresultaten, afgekeurde records en gepubliceerde datasetversies |
| `Persistence/`: databasekoppeling en opslagklassen voor jobs, assets en datasetversies | Verzorgen lezen en schrijven, voorkomen dubbel claimen van jobs en publiceren een complete datasetversie pas na succesvolle verwerking |
| `Services/AssetService`, `InsightService` en `ExportService` | Selecteren opgeslagen assets, berekenen kwaliteitsmaten en leveren GeoJSON- en CSV-exports; houden rekening met gebiedsfilters, onbekende waarden en lege resultaten |
| `Validation/`, `Security/` en `Configuration/` | Groeperen invoercontroles, rolbeleid en instellingen; bewaken bijvoorbeeld gebiedsgrenzen en importrechten zonder deze regels in iedere controller te herhalen |

De aanroepvolgorde wordt controller → service → verwerking of opslag. Zo hoeft een controller bijvoorbeeld niet te weten hoe een Stedin-shapefile wordt gelezen. Iedere bron krijgt eigen lees- en mappingregels, terwijl alle bronnen hetzelfde assetmodel opleveren. De precieze databasebibliotheek en verdeling van de opslagklassen blijven een ontwerpkeuze.

Voor geometrieverwerking zijn NetTopologySuite en RD New voorzien, met lijnen als `MultiLineString`. Voor kaartuitvoer wordt een afzonderlijke WGS84-kopie met lengtegraad vóór breedtegraad gemaakt, met behoud van de RD-geometrie. ProjNET 2.1.0 is hiervoor gebouwd en aangesloten via AssetGeoJsonMapper. Eén referentiepunt is getest met voorlopige tolerantie; verdere nauwkeurigheidscontrole blijft open.

Het afzonderlijke project `backend/NetUnify.Api.Tests/` wordt voorzien voor tests van mapping, validatie, bronfouten en jobgedrag, aangevuld met integratietests voor API, opslag en rolcontrole. Vaste bronvoorbeelden maken de verwerking testbaar zonder afhankelijkheid van een live databron.

## Samenhang en voorbeeldroute

Onderstaand schema beschrijft het **beoogde vervolg**. Web-UI, echte jobs, worker en database zijn nog niet aangesloten.

```mermaid
flowchart LR
    UI[Web-UI] -->|Opdracht indienen en resultaat opvragen| API[API / controllers]
    API --> S[Services]
    S --> DB[(Database)]
    W[ImportWorker / achtergrondverwerking] -->|Job ophalen en status bewaren| DB
    W --> I[ImportService]
    I --> C[Connector per bron]
    B[Open databronnen] --> C
    C --> P[Processor en mappers]
    P -->|Assets en afkeur| I
    I --> W
    DB -->|Opgeslagen resultaat| S
    S -->|DTO / GeoJSON| API
    API --> UI
```

Bijvoorbeeld: een Admin dient via de web-UI een Liander-import in. De API controleert het verzoek en de rechten en laat een job vastleggen. Een job is één verwerkingsopdracht met een eigen ID en status. Een voorgestelde `ImportWorker` voert die opdracht op de achtergrond uit, zodat het HTTP-verzoek niet op de volledige import hoeft te wachten. Een voorgestelde `ImportService` kiest de connector en processor. Deze leveren assets en afkeurmeldingen; de worker bewaart het resultaat en werkt de status bij. De web-UI vraagt daarna via de API de voortgang en kaartgegevens op. De hosting en opslagaanpak van de worker moeten nog worden uitgewerkt.

**Huidige route:** de zes Development-routes `/dev/{bron}/sample` en `/dev/{bron}/geojson` voor liander, enexis en stedin roepen de connector en verwerking direct vanuit `Program.cs` aan. Resultaten bestaan in geheugen. Het fictieve `/api/v1/jobs`-antwoord staat daar los van. De huidige routes vormen dus nog geen duurzame jobuitvoering of publiek assets-endpoint.

## Database, identity en secrets

Het opslagvoorstel voorziet in vier hoofdonderdelen: `ImportJob` voor opdracht en voortgang, `Asset` voor geaccepteerde kabels, `QuarantineRecord` voor afkeur en `DatasetSnapshot` voor een gepubliceerde datasetversie. Het voorstel is een nieuwe versie pas na succesvolle verwerking beschikbaar te maken, zodat een mislukte import de vorige versie niet vervangt. Databasekoppeling, geometrieopslag en de benodigde opslagklassen zijn nog te bepalen. Het [infoschema](../backend/docs/architectuur.md) beschrijft de gegevens nader.

Microsoft Entra ID is voorzien voor aanmelden en de rollen Analyst en Admin. Een Analyst mag gegevens bekijken; een Admin mag ook imports starten. De API moet deze rechten per actie controleren. Deze beveiliging is nog niet geïmplementeerd; de lokale proef heeft geen werkende rolcontrole.

Voor hosting is het voorstel om een managed identity te gebruiken: een identiteit van de backend voor toegang tot Azure-voorzieningen. Key Vault is voorzien voor benodigde geheimen. Gewone instellingen blijven configuratie; geheimen horen niet in de repo of web-UI. De aanmeldstroom vanuit de frontend en de precieze toegangsrechten blijven af te stemmen.

## Deploy en pipeline

Een pipeline is een automatische reeks controles en publicatiestappen. Het voorstel is om bij een wijzigingsvoorstel eerst de backend te bouwen en de automatische tests uit te voeren. Na review en samenvoegen naar `main` volgt een reproduceerbare publicatie naar de gekozen App Service-omgeving, gevolgd door een korte HTTP-controle. Databasewijzigingen moeten daarbij beheerst kunnen worden toegepast zodra opslag is gebouwd.

De pipeline is nog niet ingericht. Frontendbuild, frontendhosting, toegang tot de API vanuit de browser en het gezamenlijke uitrolmoment moeten met de frontendwerkstroom worden afgestemd. De huidige lokale tests en handmatige routecontroles zijn een basis voor die toekomstige controles.

## Verdere uitwerking

Voor vervolgimplementatie blijven vooral frontendkoppeling, API-bbox en paginering, databaseopslag, duurzame jobuitvoering en beveiliging te beoordelen. Deze opzet rondt de volledige D03-review niet af. Technische details staan in de [backendarchitectuur](../backend/docs/architectuur.md) en [bestandsschets](../backend/docs/bestandsschets.md), bronregels in het [datasheet](../backend/docs/datasheet.md) en uitwisselingsafspraken in het [API-contract](api-contract.md). De [gedeelde scope](scope.md) beschrijft samenwerking en integratievragen.

## Gecontroleerde lokale stand op 7 december 2026

De ontwikkelaar bevestigde 144 geslaagde tests en een gezamenlijke live controle met 23 Liander-, 18 Enexis- en 3 Stedin-assets, sluitende tellingen en evenveel GeoJSON-features. Stedin leest lokaal uitgepakte bestanden, zonder automatische download; een hash over vijf componenten maakt de technische recordverwijzing bestandsversiegebonden. De [B03-afronding](../backend/docs/b03-drie-bronnen.md) legt de verschillende selecties, categorieën, mappings en grenzen vast. Het ontwerp voor worker, database, beveiliging en pipeline hierboven blijft vervolgwerk.
