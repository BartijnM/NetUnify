# Afrondingsplan en branchafspraken

## Baseline en opdracht

Branch features/d03-afronding legt op 10 december 2026 de technische bouwbasis vast. De assistent heeft vanuit de repo uitgevoerd:

~~~powershell
dotnet test backend/NetUnify.Api.Tests/NetUnify.Api.Tests.csproj --no-restore --verbosity minimal
~~~

Uitkomst: **231 geslaagd, 0 mislukt, 0 overgeslagen**. Het testcommando bouwde beide projecten; geen live bronaanroepen. Dit is een nieuwe controle door de assistent, naast de historische door de ontwikkelaar bevestigde resultaten.

De ontwikkelaar heeft backend én frontend aan de assistent toegewezen. De oude werkwijze van code overtypen is vervangen door uitvoering door de assistent. Git-commando's, commits, pushes en merges voert de ontwikkelaar uit. Er is nog geen bevestigd Azure-abonnement en geen frontendcode.

## Volgorde en acceptatie

Iedere rij is een afzonderlijke featurebranch met een afgebakende diff, relevante tests en documentatie. Infrastructuurafhankelijkheden worden zichtbaar gehouden; een lokale fake is geen cloudbewijs.

| Volgorde / branch | Inhoud | Klaar wanneer |
| --- | --- | --- |
| 1. features/d03-afronding | Scope, architectuur, API-contract, frontendopzet, cloudprofiel en acceptatie | Baseline groen, documenten consistent, resterende externe review/accountvragen benoemd |
| 2. features/b04-opslag | EF Core-repositories, SQLite-dev en SQL Server-target, schema/migraties, snapshots, claims en idempotency | Repositorytests met echte database, concurrent claim/publicatie, rollback en behoud na nieuwe service-/procesinstantie; SQL-targetcontrole vereist vóór cloud |
| 3. features/b04-uitvoering | Fout-/cancelafsluiting, uitvoerders voor drie bronnen, worker, grenzen, leases en herstel | Geen dubbele publicatie, queue/timeout, cancelrace, leaseverlies, herstart en retry met nieuwe poging gecontroleerd |
| 4. features/b04-api-export-audit | Echte publieke jobs, broncatalogus, errors/audit, exports | HTTP-integratietests voor 202/400/404/409/429, idempotency, nulresultaat, veilige exports en audit |
| 5. features/b05-inzichten | Assets-API, versievaste paginering, kwaliteit/mix en dichtheid | Bbox/CRS/limieten, snapshotwissel tussen pagina's, null/noemer nul en geometrieclip op kopie gecontroleerd |
| 6. features/frontend-basis | React/TypeScript/Vite, layout, navigatie, API-client en lokale testidentity-grens | Build/typecheck, tests, keyboard/klein scherm en casusgrens zichtbaar |
| 7. features/frontend-jobs | Echte jobs, detail, starten/cancel/retry | Loading/error/empty states, dubbele klik/idempotency en polling beëindigen bij eindstatus gecontroleerd |
| 8. features/frontend-kaart-inzichten | ArcGIS, bronlagen, filter-/snapshotcontext, kwaliteit en popups | Meerdere gebieden, geen data, ontbrekende achtergrond, paginering en onbekende waarden gecontroleerd |
| 9. features/frontend-export | Downloads en afwerking | GeoJSON/CSV bruikbaar, onbeschikbare resultaten en downloadfouten correct |
| 10. features/i01-beveiliging | Entra, serverpolicies, frontend-auth, managed identity en geheimenbeheer | Automatische 401/403/roltests; echte tenant/rollen en productieconfiguratie apart geverifieerd |
| 11. features/b01-integratie | Volledige frontend-/backendflows op dezelfde origin | Browsertests met testidentity én controle met echte Entra-configuratie; geen fictieve jobs als echte imports |
| 12. features/i02-azure-cicd | CI, deploymentartifact, infrastructuur en Azure-demo | Gratis-aanbod/kostencontrole, groene pipeline, migraties, herstart en beveiligde live controles |
| 13. features/i03-documentatie | Starten, beheer, configuratie, API, bronnen, beperkingen en kosten | Een nieuwe gebruiker kan de controleprocedure volgen; geen onterecht afgevinkte garantie |
| 14. features/i04-demo | Bewijs en demonstratie van 5–8 minuten | Drie bronnen, kwaliteit, foutpad, cancel/retry, export, rollen en pipeline aantoonbaar |

B04 blijft één hoofdpunt met meerdere commitbare subonderdelen. D03 blijft als totale review open zolang docent-review en de externe controlepunten niet werkelijk zijn bevestigd. Een voltooide technische ontwerpbranch is niet hetzelfde als oplevering van de hele casus.

## Branch openen

De ontwikkelaar controleert eerst een schone werkmap en bijgewerkte develop. Iedere Git-opdracht wordt afzonderlijk uitgevoerd; bij een fout wordt gestopt. De assistent levert de concrete branchnaam en commando's per stap.

~~~powershell
git status --short --branch
git switch develop
git switch -c features/onderdeel
~~~

Voor een volgende branch moet het vorige resultaat eerst door de ontwikkelaar gecommit en geïntegreerd zijn. Geen stashes, reset of force-push om ongecontroleerd wijzigingen mee te nemen.

## Branch afronden

De assistent levert een expliciete bestandslijst, controles, open punten en passend commitbericht. De ontwikkelaar bekijkt diff en status vóór toevoegen. Het algemene patroon hieronder wordt per branch concreet ingevuld; gebruik geen ongerichte git add van de gehele repo.

~~~powershell
git diff --stat
git status --short --branch
git add -- pad/naar/bestand
git commit -m "Onderdeel: beschrijving"
git switch develop
git merge --no-ff features/onderdeel
git branch -d features/onderdeel
~~~

Stop bij iedere fout; verwijder een branch alleen na geslaagde merge. Als een remote featurebranch is gepusht, wordt remote-opruiming afzonderlijk aangeboden na verificatie van de merge. Publicatie naar GitHub en deployment gebeuren uitsluitend op basis van door de ontwikkelaar uitgevoerde pushes/merges.

## Test- en bewijslagen

1. Bestaande 231 tests behouden als baseline.
2. Nieuwe unit-/repositorytests gebruiken vaste bronnen en tijdelijke lokale databases.
3. SQL Server-targettests verifiëren migraties, revisies, claims en transacties vóór cloudoplevering.
4. HTTP-integratietests controleren contract, autorisatie, fouten, limieten en Development-afscherming.
5. Browsertests controleren echte UI-/API-flows met een aparte testidentity.
6. Live bron- en Azure-tests worden afzonderlijk uitgevoerd en gedateerd; resultaten zijn meetmomenten.

Retries mogen brondata opnieuw ophalen; de dezelfde bits worden niet zonder beschikbaar bronarchief beloofd. Herstartbestendigheid wordt met een nieuwe host/procesinstantie gecontroleerd, niet alleen met hetzelfde singletonobject.

## Open afhankelijkheden

- Azure-abonnementstype, regio, rechten, gratis quota en eventuele toestemming voor kosten.
- Entra-tenant, registratie en werkelijke rollen.
- Stedin-herpublicatievoorwaarden en private plaatsing van de vijf broncomponenten.
- Externe docent-review en beschikbare beoordelingsrubric. Het oorspronkelijke casusdocument staat niet als bestand in deze repo; de huidige scope/TODO zijn de beschikbare basis.
- Op deze laptop is geen bruikbare SQL-tool/Docker via PATH gevonden. SQLite maakt lokaal ontwikkelen mogelijk; een SQL-targetcontrole mag daarom niet worden overgeslagen.

Deze afhankelijkheden stoppen onafhankelijk lokaal implementatiewerk niet. Ze worden alleen voor het afhankelijke opleverpunt als open vermeld.

## Definitie van afronding

De afgesproken functionaliteit is gebouwd, getest en gedocumenteerd; een beveiligde frontend en backend draaien aantoonbaar in Azure binnen de vastgelegde account-/quotagrenzen. Opslag overleeft herstart; falen, annulering en retry zijn zichtbaar; de vorige succesvolle publicatie blijft behouden bij een mislukte poging. De demo en bronbeperkingen zijn reproduceerbaar. Externe reviews en live controles worden alleen afgevinkt met daadwerkelijk bewijs.
