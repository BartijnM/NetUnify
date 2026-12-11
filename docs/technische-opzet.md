# Technische opzet NetUnify

## Status — 10 december 2026

De oplevering is een **lokale demo met frontend en backend**. Azure is uitsluitend een [optioneel migratieplan](azure-deployment.md). Dit document beschrijft de samenhang; niet ieder doelonderdeel is al gebouwd.

Aanvulling 11 december 2026 (B06): naast de vaste samples zijn er drie gebiedsprofielen. De UI stuurt de WGS84-kaartuitsnede mee. De API maakt er een omsluitend RD-kader van, controleert maximaal 25 km² en bewaart dat kader bij de job. De connector telt eerst en haalt dan pagina's van 1000 op (ArcGIS), of leest het Stedin-bestand sequentieel; boven 5000 lijnen mislukt de job zonder publicatie. Per profiel blijft één huidige publicatie. De kaart leest tot 16 pagina's van 1000 assets. Zie het [API-contract](api-contract.md#broncatalogus-en-importinvoer).

## Samenhang

~~~mermaid
flowchart LR
    UI[React / TypeScript / ArcGIS] -->|zelfde origin, cookie en CSRF| API[ASP.NET Core API]
    API --> S[Job-, asset-, inzicht- en exportservices]
    S --> DB[(Private SQLite-database)]
    API -->|weksignaal na opgeslagen opdracht| W[BackgroundService]
    W -->|claim met lease| DB
    W --> E[Uitvoerder per bron]
    E --> C[Liander / Enexis / Stedin connector]
    C --> P[Mapping, validatie en quarantaine]
    P --> E
    E --> W
    W -->|resultaat en publicatie in transactie| DB
~~~

Dezelfde applicatie serveert de gebouwde frontend en de API. Een SPA-fallback mag API-, auth- en health-routes niet naar HTML omleiden. In ontwikkeling gebruikt Vite een expliciete proxy naar de lokale API.

## Huidig tegenover te bouwen

| Onderdeel | Aanwezig | Nog te bouwen |
| --- | --- | --- |
| Bronnen | Connectors, annuleerbare processors, RD-mapping, WGS84-GeoJSON, drie uitvoerders en publieke catalogus | Echte Stedin-bestanden lokaal plaatsen en demo controleren |
| Opslag | EF Core, SQLite-migraties, duurzame jobs, claims, idempotentie, snapshots, quarantaine, audit en publicatie; worker gekoppeld | — |
| Jobs | Worker, drie bronuitvoerders, time-outs, heartbeat, herstel, echte HTTP-flows en frontendkoppeling (browsertests) | — |
| HTTP | Echte jobs-/bronnen-API, cancel/retry, errors/audit, exports, assets/inzichten met versievaste paginering, health, acht Development-routes en de gebouwde frontend op dezelfde origin met CSP | — |
| Frontend | React/TypeScript/Vite, layout, navigatie, API-client, aanmelden/afmelden, overzicht, jobs, kaart/inzichten en export; same-origin-hosting en Playwright-browsertests tegen de echte API | Startprofiel en releaseartifact (i02) |
| Beveiliging | Lokale accounts met PBKDF2-hashes, sessiecookie, CSRF per identiteit, Analyst/Admin-policies, blokkade, rate limiting en beheeropdracht | — |
| Azure | Optioneel plan en voorbereide SQL Server-provider | Geen cloudimplementatie vereist voor lokale oplevering |

De assistent heeft na I01 **489 geslaagde tests, 0 mislukt en 1 overgeslagen** uitgevoerd (na B05 458, na de jobs-API 419). De optionele live SQL Server-test is niet uitgevoerd; beide migratiemodellen en het SQL-script zijn wel offline gecontroleerd. De eerdere 231 tests vormen de historische baseline.

## Verantwoordelijkheden

- HTTP-endpoints verzorgen invoervalidatie, autorisatie en DTO's.
- Services behandelen use-cases; callers muteren geen opgeslagen jobobjecten.
- Repositories verzorgen transacties, versiecontrole, claims en snapshots.
- Een uitvoerder haalt data op en produceert een ImportResult; hij publiceert niets zelfstandig.
- De worker claimt, voert uit en laat status/resultaat/publicatie transactioneel afsluiten.
- De frontend vraagt uitsluitend de NetUnify-API om assets en bronmetadata; hij importeert zelf geen shapefiles of ArcGIS-bronrecords.

De Development-jobproef gebruikt nu de duurzame service en worker; de oude geheugenadapter blijft eerdere model-/testcode. Zie [B04-opslag](../backend/docs/b04-opslag.md) voor de werkelijk gebouwde opslag en beheercommando's.

## Lokale hosting en aanmelding

SQLite staat privé onder data/ en buiten Git/wwwroot. Migratie is een expliciete beheeractie. De lokale host moet draaien om jobs uit te voeren. Een job wordt vóór acceptatie opgeslagen; het weksignaal vervangt de database niet. Workerstartup verwerkt wachtende jobs en herstelt verlopen claims. Een herstelronde iedere 30 seconden vangt verloren weksignalen op.

Lokale accounts (tabel LocalUsers) hebben gehashte wachtwoorden en server-side Analyst/Admin-rollen. De sessie is een HttpOnly-cookie met SameSite=Strict, Secure buiten Development en 30 minuten absolute duur; een beveiligingsstempel maakt afmelden, wachtwoord-, rol- en statuswijzigingen direct effectief. Mutaties vereisen een aan de identiteit gebonden CSRF-token. Accounts ontstaan alleen via de beheeropdracht --account-action; geen hardcoded demowachtwoorden of willekeurige roleheaders. Zie [backend/README](../backend/README.md#lokale-accounts). Een volledige lokale release moet ook buiten Development werken; proefroutes blijven daar afwezig.

De API serveert de gebouwde frontend zelf (Frontend:DistPath; in Development standaard frontend/dist). Onbekende paginaroutes krijgen index.html; /api, /health, /dev en /openapi nooit. Iedere response draagt een Content-Security-Policy (eigen scripts plus 'wasm-unsafe-eval' voor ArcGIS-WebAssembly, geen inline-scripts of eval; alleen tile.openstreetmap.org als externe bron) en verdere beveiligingskoppen. Zie [backend/README](../backend/README.md#frontend-op-dezelfde-origin). De browsertests (npm run e2e) starten de echte API in Production via backend/NetUnify.E2EHost met vaste bronantwoorden.

## Build en oplevering

Backend: .NET 10 met de SDK vastgelegd in global.json (10.0.400, alleen nieuwere patches). Frontend: React/TypeScript/Vite met package-lock.json; npm ci zonder installatiescripts. Deployment naar Azure en Entra-integratie zijn geen acceptatie-eis.

**CI** (.github/workflows/ci.yml, GitHub Actions op windows-latest, alleen leesrechten, geen geheimen, geen live bronnen): backend (restore met NuGet-audit, Release-build met waarschuwingen als fout, tests), frontend (typecheck, Vitest, build, npm audit), browsertests (npm run e2e op een eigen runner, nooit tegelijk met de backendsuite) en release (artifact bouwen, rooktest zonder imports, zip met .sha256 en manifest uploaden).

**Releaseartifact** (scripts/release.ps1): gepubliceerde API (Release, framework-dependent; vereist de ASP.NET Core Runtime 10), de gebouwde frontend, startscript netunify.ps1, LEESMIJ.md en release-manifest.json met bronrevisie en SHA-256 per bestand. Database, sleutels, bronbestanden, certificaten en Development-instellingen worden geweigerd. Het startprofiel draait in Production over HTTPS met een expliciete datamap buiten het artifact; migratie en accounts blijven expliciete beheeracties. Zie [backend/README](../backend/README.md#releaseartifact-en-startprofiel). Starten, gebruik en beheer staan in de [handleiding](handleiding.md).

[Scope](scope.md) · [API-contract](api-contract.md) · [Backendarchitectuur](../backend/docs/architectuur.md) · [Afrondingsplan](afrondingsplan.md)

**Geen KLIC en geen informatie voor graafveiligheid.**
