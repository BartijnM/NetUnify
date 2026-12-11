# Afrondingsplan en branchafspraken

## Opdracht en scopewijziging — 10 december 2026

De assistent bouwt backend én frontend af. De ontwikkelaar voert alle Git-commando's, commits, pushes en merges uit. De eerdere werkwijze van code overtypen is vervangen door uitvoering door de assistent.

**Een werkende lokale demo is voldoende.** Azure-deployment, een abonnement en een Entra-tenant zijn geen vereisten. Een [optioneel Azure-migratieplan](azure-deployment.md) behoort wel tot de documentatie. Lokale gebruikersrollen blijven onderdeel van de demo.

De oorspronkelijke baseline van 231 tests is door de assistent uitgevoerd. Na B04-API: **419 geslaagd, 0 mislukt, 1 optionele live SQL Server-test overgeslagen**. Fixtures/databasecontroles zijn geen herhaalde live broncontrole.

## Scopewijziging — 11 december 2026

Na de demo vroeg de ontwikkelaar om met echte data te werken in plaats van alleen de samples: lokaal, zonder Azure en met limieten. Afgesproken is een vrij gebied dat de Admin op de kaart kiest, met maximaal 25 km² en 5000 lijnen per import. Dit is rij 15 hieronder. Het blijft een begrensde analyse- en demonstratieselectie, geen landelijke dekking en geen KLIC.

## Volgorde en acceptatie

Iedere rij is een afzonderlijke featurebranch met code, relevante controles en documentatie.

| Volgorde / branch | Inhoud | Klaar wanneer |
| --- | --- | --- |
| 1. features/d03-afronding | Scope, architectuur, API-contract en frontendopzet | Technische bouwbasis consistent; externe review afzonderlijk open |
| 2. features/b04-opslag | EF Core, SQLite, migraties, snapshots, claims en idempotentie | Echte SQLite-tests, concurrentie, rollback en behoud na nieuw proces gecontroleerd |
| 3. features/b04-uitvoering | Uitvoerders voor drie bronnen, worker, time-outs, annulering, leases en herstel | Geen dubbele publicatie; cancelrace, leaseverlies, herstart en retry gecontroleerd |
| 4. features/b04-api-export-audit | Echte jobs, broncatalogus, errors/audit en exports | HTTP-contract, idempotentie, limieten, nulresultaat en veilige exports gecontroleerd |
| 5. features/b05-inzichten | Assets-API, versievaste paginering, kwaliteit/mix en dichtheid | Bbox/CRS/limieten, snapshotwissel, null/noemer nul en geometriekopie gecontroleerd |
| 6. features/frontend-basis | React/TypeScript/Vite, layout, navigatie en API-client | Build/typecheck, tests, keyboard/klein scherm en casusgrens zichtbaar |
| 7. features/frontend-jobs | Echte jobs, detail, starten/cancel/retry | Loading/error/empty, idempotentie en polling tot eindstatus gecontroleerd |
| 8. features/frontend-kaart-inzichten | ArcGIS, bronlagen, filters, kwaliteit en popups | Meerdere gebieden, geen data, ontbrekende achtergrond en onbekende waarden gecontroleerd |
| 9. features/frontend-export | Downloads en afwerking | GeoJSON/CSV bruikbaar; downloadfouten en ontbrekende resultaten correct |
| 10. features/i01-beveiliging | Lokale accounts, wachtwoordhashing, cookies, CSRF en Analyst/Admin | Aanmelden/uitloggen, 401/403, rolgrenzen en CSRF gecontroleerd; geen standaardwachtwoord in Git |
| 11. features/b01-integratie | Volledige frontend-/backendflows op dezelfde origin | Browsertests met lokale accounts; echte imports herkenbaar en geen fictieve jobs als bewijs |
| 12. features/i02-ci-demo | CI en reproduceerbaar lokaal releaseartifact | Groene build/tests; lokale start, migratie en herstart uit artifact gecontroleerd |
| 13. features/i03-documentatie | Starten, beheer, accounts, API, bronnen, beperkingen en optioneel Azure-plan | Een nieuwe gebruiker kan de lokale demo volgens de handleiding starten |
| 14. features/i04-demo | Bewijs en demonstratie van 5–8 minuten | Drie bronnen, kwaliteit, foutpad, cancel/retry, export en rollen aantoonbaar |
| 15. features/b06-gebiedsimport | Echte data voor een zelf gekozen gebied, lokaal en begrensd | Weigeringen (gebied, aantal), paginering, idempotentie en overlapmelding getest; live import per bron vastgelegd |

B04 is afgerond voor de beperkte lokale profielen en SQLite: opslag, uitvoering, jobs-API, cancel/retry, quarantaine, exports en audit zijn aangesloten en gecontroleerd. B05 (assets-/inzichten-API) is gebouwd en gecontroleerd: 458 geslaagde tests door de assistent, 0 mislukt, 1 optionele SQL-test overgeslagen. De frontendbasis (features/frontend-basis) is gebouwd en gecontroleerd met 20 Vitest-tests, typecheck/build, een rooktest achter de Vite-proxy en screenshots op 1280/600 px. De jobsschermen (features/frontend-jobs: lijst, detail, starten, annuleren en retry) zijn gebouwd en met in totaal 38 Vitest-tests tegen nep-API-antwoorden gecontroleerd; een browserflow met echte jobs volgt na I01, omdat de API zonder aanmelding terecht 401 geeft. Kaart en inzichten (features/frontend-kaart-inzichten, ArcGIS 5.2.13 met zelf gehoste assets en OSM-achtergrond) zijn gebouwd en gecontroleerd met 54 Vitest-tests in totaal en een visuele controle met een tijdelijke fixtureharness in headless Edge; ook dit nog niet met echte brondata via de API. Exports (features/frontend-export: GeoJSON en quarantaine-CSV op jobdetail en kaart) zijn gebouwd en gecontroleerd met 63 Vitest-tests in totaal en een echte download in een tijdelijke harness; downloaden van een echte import volgt na I01. Lokale accounts en aanmelden (features/i01-beveiliging, backend I01 en frontend F02) zijn gebouwd en gecontroleerd: 489 geslaagde backendtests (0 mislukt, 1 overgeslagen), waaronder Analyst 403 en Admin 202 op het starten van een import, 71 Vitest-tests en een echte rooktest met tijdelijke database, via de beheeropdracht aangemaakte accounts en headless Edge. Er staat geen standaardwachtwoord in Git. De integratie (features/b01-integratie, backend B01 en frontend F08) is gebouwd en gecontroleerd: de API serveert de frontend vanaf dezelfde origin met CSP en beveiligingskoppen, en 13 Playwright-browsertests in Edge draaien tegen de echte API in Production met lokale accounts en echte, herkenbare imports (geen fictieve jobs; het sjabloonendpoint /WeatherForecast is verwijderd). De bronnen zijn daarin vaste HTTP-antwoorden en een tijdelijke shapefile, geen live broncontrole. De assistent voerde vier volledige browserruns achter elkaar geslaagd uit, plus 508 geslaagde backendtests (0 mislukt, 1 overgeslagen) en 71 Vitest-tests. CI en het releaseartifact (features/i02-ci-demo) zijn gebouwd: een GitHub Actions-workflow voor backend, frontend, browsertests en release, en een reproduceerbaar artifact met startprofiel in Production. De assistent controleerde lokaal dezelfde stappen (508/0/1, 71 Vitest-tests, e2e 13/13), twee builds met identieke bestandshashes en een rooktest uit het artifact met tijdelijke datamap, migratie, eigen accounts, een Stedin-import uit lokale bestanden en een herstart; de ontwikkelaar bevestigde daarna de eerste groene run op GitHub. De documentatie (features/i03-documentatie) is gebouwd: een [handleiding](handleiding.md) voor starten, gebruik, beheer, configuratie, API, bronvermelding, beperkingen en probleemoplossing, plus een bijgewerkt API-contract en Azure-plan en de bronvermelding in de app. De assistent volgde de handleiding stap voor stap vanuit een uitgepakt artifact met een lege datamap, inclusief aanmelden in headless Edge. De demo (features/i04-demo) is gebouwd: een [draaiboek](demo.md) van 5–8 minuten met terugvalopties en bewijs per onderdeel, plus scripts/demo-voorbereiden.ps1. De assistent voerde dat script op 11 december 2026 uit vanuit het artifact, met live Liander- en Enexis-imports en Stedin uit lokale bestanden. Het gaf 40 geslaagde controles: drie bronnen, een echte mislukte import, annuleren, rollen, exports, mappingversie en kwaliteit. Daarna speelde de assistent het draaiboek na in headless Edge, inclusief opnieuw proberen en annuleren via de UI. De demonstratie zelf doet de ontwikkelaar. Op verzoek van de ontwikkelaar is daarna de gebiedsimport (features/b06-gebiedsimport) gebouwd. De Admin kiest op de kaart een vrij gebied en importeert daar echte lijnen van één bron, lokaal en zonder Azure. De grens is 25 km² en 5000 lijnen per import; de vaste samples blijven bestaan. De assistent controleerde dit op 11 december 2026 met 549 geslaagde backendtests (0 mislukt, 1 overgeslagen), 78 Vitest-tests, e2e 14/14 en een live import per bron vanuit het artifact (Liander 2660, Enexis 2315 en Stedin 3919 lijnen op ongeveer 4 km²). D03 blijft als totale review open zolang de externe docent-review niet is bevestigd. Optionele cloudvoorzieningen worden niet als gebouwd afgevinkt.

## Branch openen

De ontwikkelaar voert iedere Git-opdracht afzonderlijk uit en stopt bij een fout. Begin met een gecontroleerde werkmap; de assistent geeft steeds de concrete branchnaam.

~~~powershell
git status --short --branch
git switch develop
git switch -c features/onderdeel
~~~

Voor een volgende branch moet het vorige resultaat eerst gecommit en geïntegreerd zijn. Geen reset, force-push of geforceerde verwijdering voor ongecontroleerde wijzigingen.

## Branch afronden

De assistent levert de expliciete bestanden, controles, open punten en een commitbericht. De ontwikkelaar bekijkt diff/status en voegt uitsluitend de betrokken bestanden toe.

~~~powershell
git diff --stat
git status --short --branch
git add -- pad/naar/bestand
git commit -m "Onderdeel: beschrijving"
git switch develop
git merge --no-ff features/onderdeel
git branch -d features/onderdeel
~~~

Stop bij iedere fout; verwijder alleen na een geslaagde merge. Remote-opruiming volgt uitsluitend wanneer een remote branch bestaat en de merge is gecontroleerd.

## Bewijs en afhankelijkheden

Unit-, SQLite-, HTTP- en browsercontroles gebruiken vaste fixtures waar nodig. Live broncontroles worden afzonderlijk gedateerd. Retry haalt mogelijk gewijzigde live data op; bitidentieke herhaling is zonder bronarchief niet beloofd. Herstartbestendigheid wordt met een nieuwe procesinstantie gecontroleerd.

Voor de lokale demo zijn de vijf Stedin-bestanden privé nodig. Bronbeperkingen blijven zichtbaar; openbare herpublicatie is geen onderdeel van de lokale oplevering. Externe docent-review en de originele rubric blijven afzonderlijk open; het oorspronkelijke casusdocument staat niet als bestand in deze repo.

Een echte SQL Server-providercontrole en account-/quota-/Entra-controles zijn uitsluitend nodig wanneer later voor cloudmigratie wordt gekozen. De huidige live SQL-test is expliciet overgeslagen, geen SQL Server-succesbewijs en geen blokkade voor de SQLite-demo.

## Definitie van afronding

Frontend en backend draaien aantoonbaar lokaal met echte imports, beveiligde rollen, duurzame opslag en een reproduceerbare startprocedure. Falen, annulering en retry zijn zichtbaar; de vorige succesvolle publicatie blijft behouden bij een mislukte poging. Kaart, inzichten en exports werken binnen de vaste selecties. Tests, demo, bronbeperkingen en het optionele Azure-plan zijn gedocumenteerd. Externe beoordelingen worden alleen afgevinkt met daadwerkelijk bewijs.
