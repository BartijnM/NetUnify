# NetUnify

NetUnify zet open liggingsdata van Liander, Enexis en Stedin om naar één assetmodel voor jobs, kwaliteitsinzichten, kaartweergave en exports.

**Open liggingsdata voor analyse en demonstratie. Geen KLIC en geen informatie voor graafveiligheid.**

## Actuele stand — 10 december 2026

De backend bevat drie beperkte bronpaden en een duurzame uitvoeringsketen met SQLite, claims, worker, annulering, retry en herstel. De publieke jobs-API leest nu echte opgeslagen jobs en biedt broncatalogus, detail, errors/audit, annuleren/retry en GeoJSON-/CSV-exports. De fictieve JobService wordt niet meer door de API gebruikt. B04 is afgerond voor deze lokale, begrensde profielen.

De assistent heeft op 10 december 2026 de volledige suite uitgevoerd: **419 geslaagd, 0 mislukt, 1 overgeslagen**. Dat zijn 52 nieuwe geslaagde HTTP-/cursor-/exportcontroles boven op 367. De optionele live SQL Server-test blijft overgeslagen zonder testserver. Vaste HTTP-antwoorden en tijdelijke shapefiles zijn gebruikt; dit is geen herhaalde live broncontrole. Historisch bevestigde de ontwikkelaar 23/18/3 geaccepteerde bronrecords; zie [B03](backend/docs/b03-drie-bronnen.md).

De doel-API is beschermd: Analyst/Admin lezen, Admin muteren, met CSRF op mutaties. **Lokale aanmelding wordt pas in I01 gebouwd.** Tot die tijd geeft de gewone app zonder geldige sessie 401; de integratietests gebruiken een uitsluitend in de testhost geregistreerde identiteit. De Development-jobproef blijft lokaal beschikbaar. Health en CSRF-bootstrap zijn anoniem bereikbaar.

B05 voegt GET /api/v1/assets (versievast gepagineerde GeoJSON met bbox-/bron-/spannings-/materiaalfilters) en GET /api/v1/insights (importkwaliteit, selectiemix en gebiedsgebonden dichtheid) toe. Na B05 voerde de assistent de volledige suite uit: **458 geslaagd, 0 mislukt, 1 overgeslagen**, met tijdelijke databases en fixtures; zie [B05](backend/docs/b05-inzichten.md).

De frontendbasis (React/TypeScript/Vite) staat in [frontend](frontend/README.md): layout, navigatie, API-client, sessiestatus en een overzicht met echte broncatalogus. De assistent controleerde 20 frontendtests, typecheck/build en een rooktest achter de Vite-proxy. Daarna zijn jobslijst, jobdetail (polling, voorlopige tellingen, quarantaine, audit) en starten/annuleren/retry voor Admin gebouwd; in totaal 38 frontendtests slagen. Daarna kwamen de ArcGIS-kaart (drie bronlagen, filters, gebied, popups, bronversies) en de kwaliteitsinzichten; in totaal 54 frontendtests slagen, plus een visuele controle met een tijdelijke harness. Daarna kwamen GeoJSON- en quarantaine-CSV-exports met geblokkeerde acties en nette downloadfouten; in totaal 63 frontendtests slagen.

Het opleverdoel blijft een lokale demo met backend én frontend. Een optioneel Azure-plan volstaat. Lokale accounts, integratie, CI en docent-review volgen nog.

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
| [B04-API](backend/docs/b04-api-export-audit.md) | Echte jobs, toegang, cursors, exports en audit |
| [B05-inzichten](backend/docs/b05-inzichten.md) | Assets-API, versievaste paginering, bbox, kwaliteit, mix en dichtheid |
| [Datasheet](backend/docs/datasheet.md) | Bronfeiten, mappings en open bronvragen |
| [Frontend](frontend/README.md) | Gekozen frontendopzet en schermen |
| [Frontend-TODO](frontend/TODO.md) | Frontendtaken en controles |

Een ontwerpafspraak beschrijft te bouwen gedrag. Alleen een vastgelegde uitgevoerde controle bewijst dat gedrag.
