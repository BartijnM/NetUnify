# Scope en samenwerking

## Opdracht en actuele oplevering

Op 10 december 2026 heeft de ontwikkelaar toestemming gegeven om de **volledige backend en frontend** te laten afbouwen. De assistent implementeert, test en documenteert; de ontwikkelaar voert Git-commando's, commits, pushes en merges uit.

De ontwikkelaar heeft daarna verduidelijkt dat een **werkende lokale demo voldoende is**. Azure-deployment is geen vereiste meer. Een document dat beschrijft hoe een cloudmigratie zou werken maakt wel deel uit van de oplevering. De eerdere afzonderlijke frontendontwikkelaar en verplichte cloudoplevering zijn hiermee vervangen.

Een technisch ontwerp, testfixture of optioneel cloudplan wordt niet als gerealiseerde productievoorziening of docent-review afgevinkt.

## Afbakening

- Drie bestaande, beperkte elektriciteitsbronprofielen naar hetzelfde assetmodel, plus per bron een begrensde gebiedsimport (B06).
- Duurzame lokale jobs, begrensde uitvoering, annulering, retry, quarantaine, audit en exports.
- Gepubliceerde datasetversies, een begrensde assets-API en kwaliteitsinzichten.
- Een lokale webfrontend met aanmelden, Analyst/Admin-rollen, jobs, kaart, filters, inzichten en export.
- Reproduceerbaar lokaal starten, CI-controles en een demonstratie van 5–8 minuten.
- Bronvermelding, beperkingen, beheerhandleiding en een optioneel Azure-migratieplan.

**Geen KLIC en geen informatie voor graafveiligheid.** Deze tekst blijft zichtbaar in UI en documentatie.

Landelijke dekking, onbeperkte imports, betrouwbare objectidentiteit tussen bronpublicaties en gelijkwaardigheid van de drie netselecties vallen buiten scope. LS/MS en verschillende gebieden mogen niet als inhoudelijk gelijkwaardige volledige netten worden vergeleken.

## Bronnen

De vaste Liander-LS- en Enexis-MS-bbox en de eerste drie actieve Stedin-MS-records blijven de sampleprofielen. De kaartbbox filtert reeds opgeslagen assets en verandert niet de bronselectie.

Scopewijziging 11 december 2026 (B06): op verzoek van de ontwikkelaar mag de Admin ook een zelf gekozen gebied importeren met echte data, per bron, lokaal en begrensd. De grens is 25 km² en 5000 lijnen per import; daarboven volgt een weigering zonder publicatie. Dit blijft een begrensde analyse- en demonstratieselectie: geen landelijke dekking, geen onbeperkte import en geen KLIC.

Peildatum, ID-stabiliteit en herpublicatievragen blijven in het [datasheet](../backend/docs/datasheet.md) zichtbaar. Stedin-componenten blijven buiten Git, wwwroot en publieke downloads. De lokale oplevering publiceert geen dataset op internet. Een eventuele latere externe publicatie vereist een afzonderlijke controle van de toepasselijke voorwaarden.

## Bouwkeuzes

| Onderdeel | Keuze |
| --- | --- |
| Backend | Bestaande ASP.NET Core/.NET 10-applicatie |
| Frontend | React, TypeScript, Vite en ArcGIS Maps SDK for JavaScript |
| Browser/API | Eén origin; Vite-proxy tijdens ontwikkeling |
| Demo-opslag | EF Core met een private SQLite-database onder data/ |
| Optionele cloudopslag | SQL Server/Azure SQL-provider en migraties voorbereid; live targettest blijft open |
| Geometrie | RD-MultiLineString/WKB met SRID/envelope; aparte WGS84-kopie voor kaart/export |
| Uitvoering | BackgroundService binnen de lokale app; databaseclaims, begrensde weksignalen en herstel |
| Aanmelding | Lokale accounts met gehashte wachtwoorden, Analyst/Admin, HttpOnly-sessioncookie en CSRF-bescherming |
| Azure | Alleen een toekomstig migratie-/kostenplan; geen account of resources nodig voor de demo |

Lokale demoaccounts krijgen geen in Git vastgelegd standaardwachtwoord. Setup en documentatie moeten het aanmaken en veilig bewaren van eigen demo-inloggegevens ondersteunen. De backend bepaalt de rol; een dropdown die zomaar een Admin-roleheader verstuurt geldt niet als gerealiseerde aanmelding.

Entra ID, managed identity en Key Vault blijven onderdelen van het optionele cloudontwerp. Zij worden niet als werkend geïmplementeerd voorgesteld.

## Werkwijze en bewijs

Iedere featurebranch levert een samenhangend, getest onderdeel op. De assistent voert geen Git-commando's uit en geeft de ontwikkelaar de concrete open-/commit-/merge-/sluitcommando's. Stop bij Git-fouten; geen reset, force-push of geforceerde verwijdering voor ongecontroleerde wijzigingen.

Unit-, database-, HTTP- en browsercontroles gebruiken herkenbare fixtures waar nodig. Live broncontroles worden afzonderlijk gedateerd. Historische logs houden hun oorspronkelijke bewijsbron; nieuwe zelf uitgevoerde controles worden als zodanig vermeld.

Docent-review en een eventuele originele beoordelingsrubric blijven externe gegevens. De oorspronkelijke casus staat niet als bestand in deze repo. Cloudvoorzieningen uit de oude planning worden niet stilzwijgend als gebouwd afgevinkt; de gewijzigde lokale opleverscope is hier expliciet vastgelegd.

[Technische opzet](technische-opzet.md) · [API-contract](api-contract.md) · [Afrondingsplan](afrondingsplan.md) · [Optioneel Azure-plan](azure-deployment.md)
