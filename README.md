# NetUnify

NetUnify zet open liggingsdata van Liander, Enexis en Stedin om naar één assetmodel voor jobs, kwaliteitsinzichten, kaartweergave en exports.

**Open liggingsdata voor analyse en demonstratie. Geen KLIC en geen informatie voor graafveiligheid.**

## Actuele stand — 10 december 2026

De backend bevat drie beperkte bronpaden en een gekoppelde duurzame uitvoeringsketen: SQLite, claims, worker, bronuitvoerders, time-outs, annulering, herstel en atomische publicatie. POST /dev/jobs/sample start nu een echte lokale Liander-poging; GET /dev/jobs/{id} leest de opgeslagen status. Het publieke GET /api/v1/jobs blijft nog fictief en onafhankelijk van die proef.

De assistent heeft op 10 december 2026 de volledige suite uitgevoerd: **367 geslaagd, 0 mislukt, 1 overgeslagen**. Dit bevat 62 nieuwe geslaagde uitvoeringscontroles boven op de opslagstand van 305. De overgeslagen live SQL Server-test blijft optioneel. Vaste HTTP-antwoorden en tijdelijke shapefiles zijn gebruikt; dit is geen herhaalde live broncontrole. De ontwikkelaar bevestigde historisch 23/18/3 geaccepteerde Liander-/Enexis-/Stedin-records met evenveel GeoJSON-features; zie [B03](backend/docs/b03-drie-bronnen.md).

Het opleverdoel is een lokale demo met backend én frontend, SQLite en lokale Analyst/Admin-accounts. Een optioneel Azure-migratieplan volstaat. Publieke doelroutes, frontend, lokale aanmelding en docent-review volgen nog. Er zijn geen cloudresources aangemaakt.

## Wegwijzer

| Document | Inhoud |
| --- | --- |
| [Scope](docs/scope.md) | Opdracht, grenzen en verantwoordelijkheden |
| [Technische opzet](docs/technische-opzet.md) | Samenhang frontend, API, worker en opslag |
| [API-contract](docs/api-contract.md) | Doelcontract en afzonderlijk de huidige routes |
| [Afrondingsplan](docs/afrondingsplan.md) | Featurebranches en acceptatiecriteria |
| [Azure-deployment](docs/azure-deployment.md) | Optioneel cloudmigratieplan, accountvoorwaarden en kosten |
| [Backend](backend/README.md) | Starten en huidige Development-routes |
| [Backend-TODO](backend/TODO.md) | Gecontroleerde en open backendtaken |
| [Architectuur](backend/docs/architectuur.md) | Gegevensmodel, claims, herstel en publicatie |
| [B04-opslag](backend/docs/b04-opslag.md) | Gebouwde databasebasis, beheercommando’s en testbewijs |
| [B04-uitvoering](backend/docs/b04-uitvoering.md) | Worker, bronuitvoerders, herstel en lokale jobproef |
| [Datasheet](backend/docs/datasheet.md) | Bronfeiten, mappings en open bronvragen |
| [Frontend](frontend/README.md) | Gekozen frontendopzet en schermen |
| [Frontend-TODO](frontend/TODO.md) | Frontendtaken en controles |

Een ontwerpafspraak beschrijft te bouwen gedrag. Alleen een vastgelegde uitgevoerde controle bewijst dat gedrag.
