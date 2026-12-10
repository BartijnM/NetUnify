# Optioneel Azure-migratieplan

## Status — 10 december 2026

**De oplevering is een lokale demo. Azure-deployment is niet vereist.** Dit bestand beschrijft hoe NetUnify later naar Azure zou kunnen worden verplaatst. De ontwikkelaar heeft geen bevestigd abonnementstype. Er zijn geen cloudresources aangemaakt, geen accounts geregistreerd en geen betaalde voorzieningen aangezet.

De lokale applicatie gebruikt SQLite, lokale accounts met Analyst/Admin en één ASP.NET Core-host voor frontend, API en worker. Dat is allemaal gebouwd; het releaseartifact en de lokale werking staan in de [handleiding](handleiding.md). Dit plan gaat uit van dat artifact. De optionele SQL Server-provider en migraties zijn voorbereid. Die voorbereiding en gegenereerde scripts bewijzen geen werkende SQL Server- of Azure-installatie; de live providercontracttest blijft optioneel en expliciet overgeslagen zolang geen testserver is ingesteld.

## Mogelijke doelarchitectuur

| Lokaal | Mogelijke Azure-invulling |
| --- | --- |
| ASP.NET Core serveert React-frontend en API | Eén App Service met dezelfde HTTPS-origin |
| BackgroundService in de lokale app | Worker binnen de host of een afzonderlijke, op aanvraag startende job |
| Private SQLite-database | Azure SQL met de SQL Server-provider, schema/migraties en aparte dataoverdracht |
| Private Stedin-bestanden | Private opslag, eventueel Blob Storage met managed identity |
| Lokale accounts, cookies en rollen | Entra ID-aanmelding met dezelfde server-side Analyst/Admin-policies |
| Lokale configuratie/geheimen | Managed identity en waar nodig Key Vault |
| Lokaal releaseartifact en CI (GitHub Actions, gebouwd) | Hetzelfde artifact (app\ en frontend\) als deploymentpakket; een extra deploystap met federatieve aanmelding (OIDC) vanaf main, na review |
| Data Protection-sleutels in datamap\keys | Gedeelde sleutelopslag (bijvoorbeeld Blob Storage) beschermd met Key Vault, nodig zodra er meer dan één instantie of een herstart op andere hardware is |
| HTTPS met ontwikkel- of eigen certificaat in Kestrel | TLS door App Service met een beheerd certificaat; de app blijft cookies als Secure markeren |

Aandachtspunten bij het artifact: de publicatie is framework-dependent (.NET 10) en bevat al een web.config voor IIS/App Service. netunify.ps1 is een Windows-hulpscript; in Azure komen dezelfde instellingen (Storage, Api:KeyRingPath of de vervangende sleutelopslag, Frontend:DistPath, Worker) uit App Settings. SQLite op een gedeelde App Service-schijf is niet geschikt voor meer dan één instantie; daarom de SQL Server-provider. Migratie en accountbeheer blijven expliciete beheeracties en horen niet in de gewone start.

Een providerconfiguratie omzetten kopieert geen gegevens. Een echte migratie vereist export/import van jobs, historie, RD-WKB, snapshots en publicatieverwijzingen, gevolgd door tellingen, hashes/roundtrip en integriteitscontrole. Maak eerst een backup; vervang nooit ongemerkt de lokale demodatabase.

## Account- en kostencontrole

Controleer eerst abonnement, tenant, regio, quota en rechten. Een gratis Azure-account, tijdelijk tegoed en blijvend gratis maandquota zijn verschillende dingen. Een budgetmelding is geen harde bestedingsstop. Er wordt geen kosteloze 24/7-productiegarantie beloofd.

App Service F1 kan een kleine demo hosten, maar heeft beperkte CPU/opslag en geen Always On. Een slapende host verwerkt geen achtergrondjobs; de duurzame lease-/herstelregels blijven dus nodig. [Free-prijsprofiel](https://azure.microsoft.com/en-us/pricing/details/app-service/linux/) · [Always On-beperking](https://learn.microsoft.com/en-us/troubleshoot/azure/app-service/troubleshoot-performance-slow-web-app)

Azure SQL Free kent maandquota en kan bij uitputting pauzeren. Kies waar passend Auto-pause the database until next month en controleer de daadwerkelijke eligibility. Dit aanbod is niet hetzelfde als gratis onbeperkte hosting van de hele oplossing. [SQL Free](https://learn.microsoft.com/en-us/azure/azure-sql/database/free-tier?view=azuresql)

Container Apps Consumption met op aanvraag startende jobs is een alternatief, geen automatische gratis vervanging. Het kent gratis hoeveelheden en mogelijke meerkosten. [Facturering](https://learn.microsoft.com/en-us/azure/container-apps/billing) · [Jobs](https://learn.microsoft.com/en-us/azure/container-apps/jobs)

Key Vault, opslag, logging, netwerk en andere resources kunnen eigen quota, looptijden en kosten hebben. [Gratis diensten](https://azure.microsoft.com/en-gb/pricing/free-services) · [Kosten vermijden](https://learn.microsoft.com/en-us/azure/cost-management-billing/manage/avoid-charges-free-account)

## Stappen voor een latere migratie

1. Bevestig cloudscope en kostenplafond; maak uitsluitend met toestemming resources aan.
2. Kies een passende runtime/SKU/regio en een afzonderlijke resourcegroep.
3. Voer de optionele SQL Server-providercontracttest uit op een eigen NetUnifyTests_-database. Controleer schema, claims, transacties, collation, migraties en herstel.
4. Maak de cloudschema's met een deploymentidentiteit; geef de runtime-identiteit minimale rechten. Start de webapp niet met automatische onbeheerde DDL.
5. Kopieer en verifieer de relevante gegevens en publicatieverwijzingen. Behoud onbekende peildata als null.
6. Plaats de vijf samenhangende Stedin-componenten privé en controleer PRJ/CPG en het vijfcomponentenhashalgoritme. Circa 806 MB brondata vraagt een aparte opslag-/quotacontrole.
7. Richt Entra-registratie, redirect-URI, doelgroep/scopes, rollen en gebruikerstoewijzing in. De lokale cookie-/CSRF-grens mag niet als Entra-integratie worden voorgesteld.
8. Configureer Storage:Provider=SqlServer en een veilige connectionstring. Managed identity verdient de voorkeur; geheimen horen niet in Git of frontend.
9. Publiceer dezelfde gebouwde frontend/API, met expliciete workergrenzen, HTTPS, geschikte sleutelopslag en Development-routes uitgeschakeld.
10. Controleer echte aanmelding, 401/403, drie bronnen, foutpad, cancel/retry, exports en een hostherstart. Het oude claimtoken mag niets publiceren.
11. Controleer de voorwaarden vóór externe bronherpublicatie. De lokale demo is daarvoor geen vrijgave.
12. Leg stop-/backup-/verwijderstappen, werkelijk resourcegebruik en eventuele kosten vast.

Exacte CLI-/portalcommando's horen bij het dan beschikbare abonnement en de uiteindelijke release. De bestaande CI bouwt en test alleen; een infrastructuurtemplate of deploystap bestaat niet en wordt hier niet als uitvoerbaar gepresenteerd.

## Wat is nu wel en niet bewezen?

Lokaal bewezen: SQLite-migraties, repositorygedrag, claims, rollback en teruglezen vanuit een nieuw proces ([B04-opslag](../backend/docs/b04-opslag.md)); lokale accounts, rollen en CSRF; de frontend op dezelfde origin met browsertests; een groene CI-run op GitHub; en start, migratie en herstart vanuit het releaseartifact in Production.

Niet bewezen: cloudkosten/eligibility, live SQL Server, Entra, managed identity, Key Vault, gedeelde sleutelopslag, externe bronvrijgave en een Azure-deployment. Dit zijn **geen blokkades voor de lokale demo**, en ook geen reeds afgevinkte cloudresultaten.
