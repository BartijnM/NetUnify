# Optioneel Azure-migratieplan

## Status — 10 december 2026

**De oplevering is een lokale demo. Azure-deployment is niet vereist.** Dit bestand beschrijft hoe NetUnify later naar Azure zou kunnen worden verplaatst. De ontwikkelaar heeft geen bevestigd abonnementstype. Er zijn geen cloudresources aangemaakt, geen accounts geregistreerd en geen betaalde voorzieningen aangezet.

De beoogde lokale applicatie gebruikt SQLite, lokale gebruikersrollen en één ASP.NET Core-host voor frontend/API/worker. SQLite-opslag en worker zijn gebouwd en gekoppeld; frontend en lokale aanmelding volgen nog. Zie [B04-uitvoering](../backend/docs/b04-uitvoering.md). De optionele SQL Server-provider en migraties zijn voorbereid. Die voorbereiding en gegenereerde scripts bewijzen geen werkende SQL Server- of Azure-installatie; de live providercontracttest blijft optioneel en expliciet overgeslagen zolang geen testserver is ingesteld.

## Mogelijke doelarchitectuur

| Lokaal | Mogelijke Azure-invulling |
| --- | --- |
| ASP.NET Core serveert React-frontend en API | Eén App Service met dezelfde HTTPS-origin |
| BackgroundService in de lokale app | Worker binnen de host of een afzonderlijke, op aanvraag startende job |
| Private SQLite-database | Azure SQL met de SQL Server-provider, schema/migraties en aparte dataoverdracht |
| Private Stedin-bestanden | Private opslag, eventueel Blob Storage met managed identity |
| Lokale accounts, cookies en rollen | Entra ID-aanmelding met dezelfde server-side Analyst/Admin-policies |
| Lokale configuratie/geheimen | Managed identity en waar nodig Key Vault |
| Lokaal releaseartifact / CI | Na review een pipeline met deployment en controle vanaf main |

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

Exacte CLI-/portalcommando's horen bij het dan beschikbare abonnement en de uiteindelijke release. Een infrastructuurtemplate of echte pipeline die nog niet bestaat wordt hier niet als uitvoerbaar gepresenteerd.

## Wat is nu wel en niet bewezen?

Bewezen op deze laptop: SQLite-migraties, repositorygedrag, claims, rollback, resultaten en teruglezen vanuit een nieuw proces; zie [B04-opslag](../backend/docs/b04-opslag.md).

Niet bewezen: cloudkosten/eligibility, live SQL Server, Entra, managed identity, Key Vault, externe bronvrijgave en een Azure-deployment. Dit zijn **geen blokkades voor de lokale demo**, en ook geen reeds afgevinkte cloudresultaten.
