# NetUnify

NetUnify zet open liggingsdata van Liander, Enexis en Stedin om naar één assetmodel. De C# / ASP.NET Core-backend verwerkt lokaal drie beperkte bronselecties en levert GeoJSON voor kaartweergave. Jobs met opslag, kwaliteitsinzichten, beveiliging en frontendintegratie zijn vervolgwerk.

**Liggingsdata voor analyse en demonstratie. Geen KLIC en geen informatie voor graafveiligheid.** Deze grens geldt ook voor de UI.

## Stand op 7 december 2026

B02 en B03 zijn afgerond voor de beschreven lokale selecties: 23 Liander-, 18 Enexis- en 3 Stedin-assets. De ontwikkelaar bevestigde 144 geslaagde automatische tests en een live controle met sluitende tellingen en evenveel GeoJSON-features als geaccepteerde assets voor iedere bron. De precieze scope en het bewijs staan in [B03: drie bronnen](backend/docs/b03-drie-bronnen.md).

Intern gebruiken alle bronnen RD New en MultiLineString. Zes Development-routes bieden per bron een samenvatting en GeoJSON met een WGS84-geometriekopie. Het jobs-endpoint toont afzonderlijke fictieve jobs. De volledige D03-review, frontendkoppeling, publieke assets-API, database, duurzame jobuitvoering en verdere transformatienauwkeurigheid blijven open.

## Repo-indeling

| Locatie | Inhoud |
| --- | --- |
| [Backend](backend/README.md) | Starten, tests, routes en documentatie |
| [Backend-TODO](backend/TODO.md) | Taken en acceptatiecriteria |
| [Datasheet](backend/docs/datasheet.md) | Bronfeiten, mappings, controles en open vragen |
| [Architectuur](backend/docs/architectuur.md) | Backendarchitectuur en infoschema |
| `frontend/` | Bestemd voor de afzonderlijke frontendwerkstroom; nog geen frontendimplementatie toegevoegd |
| [API-contract](docs/api-contract.md) | Gedeeld API-voorstel |
| [Scope](docs/scope.md) | Gedeelde scope en integratieafspraken |

Ontwerpvoorstellen zijn geen geïmplementeerde garanties. Bronselecties verschillen in gebied en spanningsklasse; de lokale controles bewijzen geen landelijke dekking of onderlinge netvergelijkbaarheid.
