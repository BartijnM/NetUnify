# NetUnify

NetUnify zet open liggingsdata van Liander, Enexis en Stedin om naar één assetmodel voor jobs, kwaliteitsinzichten, kaartweergave en exports.

**Open liggingsdata voor analyse en demonstratie. Geen KLIC en geen informatie voor graafveiligheid.**

## Actuele stand — 10 december 2026

De backend bevat drie beperkte bronpaden, een jobmodel, lokale job-/resultaatopslag, eenmalig lokaal claimen en een Liander-jobuitvoerder. De onderdelen vormen nog geen volledige duurzame uitvoeringsketen. Twee Development-jobroutes maken en lezen wachtende voorbeeldjobs; het publieke jobsoverzicht is nog fictief.

De assistent heeft op 10 december 2026 de bestaande suite uitgevoerd: **231 geslaagd, 0 mislukt, 0 overgeslagen**. Dit is een automatische controle met vaste bronantwoorden en fixtures, geen herhaalde live controle. De ontwikkelaar bevestigde eerder 23/18/3 geaccepteerde Liander-/Enexis-/Stedin-records met evenveel GeoJSON-features. Zie [B03](backend/docs/b03-drie-bronnen.md).

De ontwikkelaar heeft opdracht gegeven backend én frontend te laten afbouwen, per featurebranch. Deze D03-branch legt het bouwontwerp vast; productie-implementatie, docent-review en Azure-accountcontroles volgen nog. Frontendcode is nog niet gebouwd. Er zijn geen Azure-resources aangemaakt.

## Wegwijzer

| Document | Inhoud |
| --- | --- |
| [Scope](docs/scope.md) | Opdracht, grenzen en verantwoordelijkheden |
| [Technische opzet](docs/technische-opzet.md) | Samenhang frontend, API, worker en opslag |
| [API-contract](docs/api-contract.md) | Doelcontract en afzonderlijk de huidige routes |
| [Afrondingsplan](docs/afrondingsplan.md) | Featurebranches en acceptatiecriteria |
| [Azure-deployment](docs/azure-deployment.md) | Gratis demoprofiel, accountvoorwaarden en deploymentstappen |
| [Backend](backend/README.md) | Starten en huidige Development-routes |
| [Backend-TODO](backend/TODO.md) | Gecontroleerde en open backendtaken |
| [Architectuur](backend/docs/architectuur.md) | Gegevensmodel, claims, herstel en publicatie |
| [Datasheet](backend/docs/datasheet.md) | Bronfeiten, mappings en open bronvragen |
| [Frontend](frontend/README.md) | Gekozen frontendopzet en schermen |
| [Frontend-TODO](frontend/TODO.md) | Frontendtaken en controles |

Een ontwerpafspraak beschrijft te bouwen gedrag. Alleen een vastgelegde uitgevoerde controle bewijst dat gedrag.
