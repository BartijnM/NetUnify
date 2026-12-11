# NetUnify

NetUnify zet open liggingsdata van Liander, Enexis en Stedin om naar één assetmodel voor jobs, kwaliteitsinzichten, kaartweergave en exports.

**Open liggingsdata voor analyse en demonstratie. Geen KLIC en geen informatie voor graafveiligheid.**

**Starten:** volg de [handleiding](docs/handleiding.md): releaseartifact bouwen of downloaden, database migreren, eigen accounts aanmaken en starten op https://localhost:7443. Daar staan ook beheer, configuratie, API, bronvermelding, beperkingen en probleemoplossing.

## Actuele stand — 10 december 2026

De backend bevat drie beperkte bronpaden en een duurzame uitvoeringsketen met SQLite, claims, worker, annulering, retry en herstel. De publieke jobs-API leest nu echte opgeslagen jobs en biedt broncatalogus, detail, errors/audit, annuleren/retry en GeoJSON-/CSV-exports. De fictieve JobService wordt niet meer door de API gebruikt. B04 is afgerond voor deze lokale, begrensde profielen.

De assistent heeft op 10 december 2026 de volledige suite uitgevoerd: **419 geslaagd, 0 mislukt, 1 overgeslagen**. Dat zijn 52 nieuwe geslaagde HTTP-/cursor-/exportcontroles boven op 367. De optionele live SQL Server-test blijft overgeslagen zonder testserver. Vaste HTTP-antwoorden en tijdelijke shapefiles zijn gebruikt; dit is geen herhaalde live broncontrole. Historisch bevestigde de ontwikkelaar 23/18/3 geaccepteerde bronrecords; zie [B03](backend/docs/b03-drie-bronnen.md).

De doel-API is beschermd: Analyst/Admin lezen, Admin muteren, met CSRF op mutaties. **Sinds I01 zijn er lokale accounts met aanmelden en afmelden**, zonder standaardaccount: maak eigen demoaccounts aan met de beheeropdracht in [backend/README](backend/README.md#lokale-accounts). Zonder geldige sessie geeft de app 401 en toont de frontend het aanmeldformulier. De integratietests gebruiken daarnaast een uitsluitend in de testhost geregistreerde identiteit. Health en CSRF-bootstrap zijn anoniem bereikbaar. Na I01 voerde de assistent de volledige backendsuite uit: **489 geslaagd, 0 mislukt, 1 overgeslagen**, plus 71 frontendtests en een echte aanmeldrooktest in headless Edge met een tijdelijke database.

B05 voegt GET /api/v1/assets (versievast gepagineerde GeoJSON met bbox-/bron-/spannings-/materiaalfilters) en GET /api/v1/insights (importkwaliteit, selectiemix en gebiedsgebonden dichtheid) toe. Na B05 voerde de assistent de volledige suite uit: **458 geslaagd, 0 mislukt, 1 overgeslagen**, met tijdelijke databases en fixtures; zie [B05](backend/docs/b05-inzichten.md).

De frontendbasis (React/TypeScript/Vite) staat in [frontend](frontend/README.md): layout, navigatie, API-client, sessiestatus en een overzicht met echte broncatalogus. De assistent controleerde 20 frontendtests, typecheck/build en een rooktest achter de Vite-proxy. Daarna zijn jobslijst, jobdetail (polling, voorlopige tellingen, quarantaine, audit) en starten/annuleren/retry voor Admin gebouwd; in totaal 38 frontendtests slagen. Daarna kwamen de ArcGIS-kaart (drie bronlagen, filters, gebied, popups, bronversies) en de kwaliteitsinzichten; in totaal 54 frontendtests slagen, plus een visuele controle met een tijdelijke harness. Daarna kwamen GeoJSON- en quarantaine-CSV-exports met geblokkeerde acties en nette downloadfouten; in totaal 63 frontendtests slagen.

**Integratie (b01-integratie):** de API serveert de gebouwde frontend vanaf dezelfde origin; na npm run build in frontend/ en de API met het http-profiel staat de app op http://localhost:5216. Browsertests (npm run e2e in frontend/) draaien met Playwright in Edge tegen de echte API in Production met lokale accounts en echte imports via de UI; de bronnen zijn daarin vaste testantwoorden, **geen live broncontrole**. De assistent voerde vier volledige browserruns geslaagd uit, plus 508 backendtests (0 mislukt, 1 overgeslagen) en 71 Vitest-tests. Zie [frontend/README](frontend/README.md#integratie-en-browsertests-featuresb01-integratie-f08).

**CI en release (i02-ci-demo):** .github/workflows/ci.yml bouwt en test backend en frontend, draait de browsertests en bouwt het releaseartifact. scripts\release.ps1 maakt lokaal artifacts\netunify-&lt;versie&gt; met de gepubliceerde API, de gebouwde frontend en netunify.ps1 (migrate, check, account, start in Production over HTTPS met een eigen datamap). De assistent controleerde twee builds met identieke bestandshashes en een rooktest uit het artifact met migratie, eigen accounts en herstart. De ontwikkelaar bevestigde de eerste groene run op GitHub (run #1, 10 december 2026). Zie [backend/README](backend/README.md#releaseartifact-en-startprofiel).

**Documentatie (i03-documentatie):** de [handleiding](docs/handleiding.md) is door de assistent stap voor stap gevolgd vanuit een uitgepakt artifact met een lege datamap, inclusief browsercontrole in Edge, het API-voorbeeld, accountbeheer, back-up en configuratie. API-contract en Azure-plan zijn bijgewerkt en de app toont de bronvermelding op de pagina Bronnen en beperkingen.

**Demo (i04-demo):** het [demodraaiboek](docs/demo.md) beschrijft een demo van 5–8 minuten met terugvalopties en een overzicht van het bewijs per onderdeel. scripts\demo-voorbereiden.ps1 maakt vanuit het artifact een nieuwe demodatamap met een echte mislukte, een geslaagde en een geannuleerde import, en met live Liander- en Enexis-gegevens. Het script controleert rollen, exports en mappingversies en schrijft een verslag. De assistent voerde het script op 11 december 2026 uit (40 controles, beide live bronnen bereikbaar) en speelde het draaiboek na in headless Edge.

**Gebiedsimport met echte data (b06-gebiedsimport, 11 december 2026):** de Admin kiest op de kaart een vrij gebied en importeert daar de echte lijnen van één bron. De grens is 25 km² en 5000 lijnen per import; daarboven mislukt de import zonder publicatie. De vaste samples blijven bestaan. De assistent controleerde de backendsuite (**549 geslaagd, 0 mislukt, 1 overgeslagen**), 78 Vitest-tests en e2e 14/14 met vaste testantwoorden. Daarnaast een live import per bron vanuit het artifact: Liander 2660, Enexis 2315 en Stedin 3919 lijnen op ongeveer 4 km². Zie het [API-contract](docs/api-contract.md#broncatalogus-en-importinvoer) en de [handleiding](docs/handleiding.md#de-demo-gebruiken).

Het opleverdoel blijft een lokale demo met backend én frontend. Een optioneel Azure-plan volstaat. De demonstratie zelf en de docent-review volgen nog.

## Wegwijzer

| Document | Inhoud |
| --- | --- |
| [Handleiding](docs/handleiding.md) | Lokale demo starten, gebruiken en beheren; API, bronvermelding, beperkingen en problemen oplossen |
| [Demo](docs/demo.md) | Draaiboek van 5–8 minuten, voorbereiding, terugvalopties en bewijs per onderdeel |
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
