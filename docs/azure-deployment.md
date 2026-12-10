# Azure-deployment en gratis demoprofiel

## Status — 10 december 2026

Dit is de beslis- en uitvoeringshandleiding voor de volgende hostingbranch, **geen reeds uitgevoerde deployment**. De ontwikkelaar heeft nog geen bevestigd abonnementstype. Azure CLI, Docker en een bruikbare lokale SQL-tool zijn tijdens de inventarisatie niet aangetroffen via PATH. Er zijn geen cloudresources aangemaakt, geen betaalde diensten aangezet en geen accountinstellingen gewijzigd.

Het doel is een complete demo binnen beschikbare gratis voorzieningen. Gratis account, gratis tegoed en blijvend gratis quota zijn verschillende zaken. Een budgetmelding is geen harde bestedingsstop. Er wordt geen kosteloze 24/7-productiegarantie beloofd.

## Gekozen applicatieprofiel

Frontend en ASP.NET Core API worden samen gepubliceerd. De worker draait aanvankelijk binnen dezelfde applicatie. Jobs en resultaten staan buiten dat proces in een duurzame database. Deze indeling vermijdt een verplichte extra frontendhost en aparte altijd draaiende worker.

Het voorkeursprofiel voor een gratis demo is **App Service F1 + Azure SQL Free**, mits het werkelijke abonnement, de regio, runtime en benodigde identityfuncties dit ondersteunen. De concrete SKU's worden pas in I02 vastgesteld na accountcontrole.

F1 ondersteunt geen Always On en heeft beperkte CPU/opslag. Een slapende of gestopte host verwerkt geen jobs. De UI maakt dit zichtbaar en de worker hervat bij opstart/wekken op basis van databaseclaims. Dit is een geaccepteerde beperking van het demoprofiel, geen bewijs van continue beschikbaarheid. [App Service Free-prijsprofiel](https://azure.microsoft.com/en-us/pricing/details/app-service/linux/) · [Always On-beperking](https://learn.microsoft.com/en-us/troubleshoot/azure/app-service/troubleshoot-performance-slow-web-app)

Azure SQL Free heeft maandquota en kan bij uitputting tot de volgende maand pauzeren. Kies **Auto-pause the database until next month**, niet betaalde overschrijding. Controleer dat het aanbod werkelijk geselecteerd is; Students Starter is volgens Microsoft niet geschikt. [SQL Free](https://learn.microsoft.com/en-us/azure/azure-sql/database/free-tier?view=azuresql)

Als dit profiel niet geschikt blijkt, is Container Apps Consumption met op aanvraag startende jobs een te beoordelen alternatief. Het kent gratis maandhoeveelheden maar ook mogelijke kosten daarboven en voor aanvullende resources. Er wordt niet automatisch overgestapt of een abonnement geüpgraded. [Consumption-facturering](https://learn.microsoft.com/en-us/azure/container-apps/billing) · [Container Apps Jobs](https://learn.microsoft.com/en-us/azure/container-apps/jobs)

## Account- en kostencontrole vóór aanmaken

De ontwikkelaar voert aanmeldingen en eventuele abonnementsregistratie zelf uit. Leg daarna vast:

1. Exact abonnementstype, tenant, regio, beschikbare quota en identiteit met benodigde rechten.
2. Of de gratis databaseaanbieding en de gewenste App Service-runtime beschikbaar zijn.
3. Eventueel tijdelijk tegoed en einddatum, zonder dit als blijvende gratis hosting te presenteren.
4. Geschatte kosten per resource, gedrag bij quota-uitputting en hoe resources worden gestopt/verwijderd.
5. Expliciete toestemming voordat een onderdeel kan factureren buiten een passend gratis aanbod.

Een standaard Azure free account kan tijdelijk tegoed en tijdelijke servicequota bieden. Dit is afhankelijk van de aanbieding en registratie. [Kosten vermijden](https://learn.microsoft.com/en-us/azure/cost-management-billing/manage/avoid-charges-free-account)

## Stedin-bestanden, geheimen en logging

De vijf uitgepakte Stedin-componenten zijn circa 806 MB. Ze zijn nu aangetroffen in Downloads, niet in de verwachte repo-datamap. Dat is een afzonderlijk implementatie-/deploymentpunt.

Voor cloudgebruik moeten alle vijf componenten privé, samenhangend en controleerbaar beschikbaar zijn. Bij F1 wordt eerst de totale beschikbare schijfruimte inclusief applicatie, packages en logs gecontroleerd. De bronbestanden horen nooit in wwwroot of een publieke deploy-download. Is de schijfruimte onvoldoende, dan wordt private Blob Storage met managed identity beoordeeld; het is geen zonder meer gratis uitbreiding.

Key Vault Standard en opslag kunnen tijd- of verbruiksgebonden gratis quota hebben; zij worden niet als onbeperkt gratis aangemaakt. Managed identity krijgt minimale rechten op SQL en waar nodig opslag/Key Vault. Geen wachtwoorden in GitHub-bestanden of frontend. [Gratis diensten en looptijden](https://azure.microsoft.com/en-gb/pricing/free-services) · [Key Vault-prijzen](https://azure.microsoft.com/en-us/pricing/details/key-vault/)

Beperk logging, retentie en diagnostiek; zet geen extra betaalde monitoring, containerregistry, private endpoints of andere voorzieningen aan zonder gerichte kostencontrole. Bewaar audit als applicatiedata in de database. Log geen tokens of volledige bronbestanden.

Stedin-herpublicatievoorwaarden worden vóór externe vrijgave vastgelegd. Een werkende lokale bronproef is daarvoor geen toestemming.

## Stappen voor I02

| Stap | Uitvoering en bewijs |
| --- | --- |
| 1. Account | Aanmelden en eligibility/kostentabel vastleggen; geen upgrade op eigen initiatief |
| 2. Resources | Afzonderlijke resourcegroep, passende app en gratis database; naamgeving/regio reproduceerbaar vastleggen |
| 3. Identity | Entra-registratie, redirect-URI, API-audience/scopes, rollen, Admin-/Analyst-toewijzing en managed identity |
| 4. Database | Migraties vooraf gecontroleerd toepassen met deploymentidentiteit; appidentiteit krijgt uitsluitend benodigde runtime-rechten |
| 5. Data | Stedin-componenten privé plaatsen, pad configureren en hashalgoritme/PRJ/CPG controleren |
| 6. Configuratie | Production, databaseprovider, identity, bronpaden, quota, sleutelpersistentie en workerlimieten configureren |
| 7. Build | GitHub Actions bouwt/test .NET en frontend en maakt één deploymentartifact |
| 8. Publicatie | Na de door de ontwikkelaar uitgevoerde merge naar main; GitHub OIDC/federatie voor Azure, geen langlevend publish-wachtwoord |
| 9. Controle | Health, aanmelden, beide rollen, drie bronjobs, resultaat, foutpad, cancel/retry, export en herstarttest |
| 10. Opruimen | Stop-/verwijderstappen, beperkingen van gratis quota en werkelijk gemeten resourcegebruik documenteren |

Er komen exacte CLI-/portalstappen en infrastructuurbestanden in I02, afgestemd op het echte abonnement. Een template die nog niet bestaat wordt hier niet als uitvoerbaar commando gepresenteerd.

Frontend en API gebruiken dezelfde HTTPS-origin. /api, /health en auth-routes mogen bij onbekende paden geen SPA-HTML opleveren. Development-routes en lokale testauth zijn uitgeschakeld. Bij ontbrekende productie-authconfiguratie wordt deployment niet als geslaagd vrijgegeven.

## Oplevercontroles

- SQL Server-migraties en repository-/claimtests op de echte targetprovider.
- Job, resultaten en huidige datasetversie blijven beschikbaar na procesherstart.
- Een verlopen claim kan geen resultaat meer publiceren.
- Een mislukte of geannuleerde import vervangt de vorige gepubliceerde versie niet.
- Analyst kan geen import starten; Admin wel. Echte Entra-aanmelding wordt getest.
- Frontend, kaart en export gebruiken echte API-antwoorden.
- Geen Development-routes of geheimen publiek bereikbaar.
- Quota en eventuele pauze zijn zichtbaar gedocumenteerd; geen 24/7-SLA suggereren.

Bewijs van een Azure-demo wordt pas toegevoegd wanneer die controles werkelijk in het account zijn uitgevoerd.
