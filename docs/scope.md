# Scope en samenwerking

## Opdracht en status

Op 10 december 2026 heeft de ontwikkelaar toestemming gegeven om de **volledige backend en frontend** van NetUnify af te bouwen. De eerdere verdeling met een andere frontendontwikkelaar is hiermee vervangen. De assistent implementeert, test en documenteert; de ontwikkelaar beheert Git-branches, commits, pushes en merges.

Deze documenten vormen de technische bouwbasis voor de komende branches. Zij zijn geen bewijs van een afgeronde docent-review, werkende frontend of bestaande Azure-deployment. Het [afrondingsplan](afrondingsplan.md) houdt die controles afzonderlijk bij.

## Afbakening van de oplevering

- Elektriciteitskabels uit drie bestaande, beperkte bronprofielen in hetzelfde assetmodel.
- Duurzame jobs met begrensde uitvoering, annulering, nieuwe retry-pogingen, quarantaine, audit en exports.
- Gepubliceerde datasetversies, begrensde assets-API en kwaliteitsinzichten.
- Een webfrontend met aanmelden, jobs, kaart, filters, inzichten en export.
- Analyst/Admin-autorisatie, reproduceerbare build/deployment en een controleerbare Azure-demo.
- Beheerhandleiding en een demo van 5–8 minuten.

**Geen KLIC en geen informatie voor graafveiligheid.** Deze tekst staat blijvend zichtbaar in de UI en documentatie.

Landelijke dekking, onbeperkte imports, betrouwbare objectidentiteit tussen bronpublicaties en onderlinge gelijkwaardigheid van de drie netselecties vallen buiten deze oplevering. LS en MS en verschillende gebieden mogen niet als een gelijkwaardige netwerkvergelijking worden gepresenteerd.

## Bronnen en gebruik

De vaste Liander-LS- en Enexis-MS-bbox en de eerste drie actieve Stedin-MS-records blijven de importscope. Selectie en datasetversie worden bij de job vastgelegd. De kaartbbox filtert reeds opgeslagen assets en verandert niet stilzwijgend de bronselectie.

Peildatum, ID-stabiliteit en herpublicatievoorwaarden blijven zichtbaar waar zij niet vastgesteld zijn; zie [datasheet](../backend/docs/datasheet.md). Een hash bewijst bestandsidentiteit, geen publicatierecht. Stedin-bronbestanden worden niet in Git, frontendbestanden of publieke downloads opgenomen. Externe publicatie van Stedin-geometrie vereist een vastgelegde controle van de toepasselijke voorwaarden; tot die controle blijft die bron op een afgeschermde lokale demo beschikbaar en wordt zij niet als publiek vrijgegeven afgevinkt.

## Technische keuzes

| Onderdeel | Bouwkeuze |
| --- | --- |
| Backend | Bestaande ASP.NET Core/.NET 10-applicatie |
| Frontend | React, TypeScript, Vite en ArcGIS Maps SDK for JavaScript |
| Browser/API | Eén origin bij deployment; Vite-proxy tijdens ontwikkeling |
| Duurzame opslag | EF Core: SQL Server/Azure SQL als deploymentdoel, SQLite als lokale ontwikkel-/testoptie |
| Geometrie | RD New MultiLineString; WKB plus SRID en envelope in opslag; aparte WGS84-uitvoerkopie |
| Uitvoering | BackgroundService binnen de applicatie, duurzame jobs/claims, begrensde lokale weksignalen |
| Azure | Kostengericht demoprofiel, eerst gratis aanbod en abonnementsrechten controleren |

De lokale SQLite-optie vervangt geen SQL Server-integratiecontrole. Die controle moet vóór Azure-oplevering op de werkelijke provider slagen.

## Werkwijze en bewijs

De assistent voert geen Git-commando's uit. Aan het begin en einde van elke branch krijgt de ontwikkelaar de benodigde commando's. Een branch wordt eerst inhoudelijk gecontroleerd; daarna commit en merget de ontwikkelaar en wordt de volgende branch vanaf bijgewerkte develop gemaakt. Mislukte Git-acties worden niet met reset, force-push of geforceerde verwijdering opgelost.

Na iedere branch worden gewijzigde onderdelen, uitgevoerde tests, resterende afhankelijkheden en commando's gerapporteerd. De assistent mag nu code en tests uitvoeren; dit vervangt de eerdere werkwijze waarin de ontwikkelaar alle code overtypte. Historische logs behouden de oorspronkelijke bewijsbron.

Docent-review, Azure-accountaanmaak, toestemming voor kosten, aanmeldingen en externe publicatie worden niet namens de ontwikkelaar verzonnen of als voltooid aangemerkt.
