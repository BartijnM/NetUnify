# Technische opzet NetUnify

## Status — 10 december 2026

De oplevering is een **lokale demo met frontend en backend**. Azure is uitsluitend een [optioneel migratieplan](azure-deployment.md). Dit document beschrijft de samenhang; niet ieder doelonderdeel is al gebouwd.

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
| Jobs | Worker, drie bronuitvoerders, time-outs, heartbeat, herstel en echte HTTP-flows | Frontendkoppeling |
| HTTP | Echte jobs-/bronnen-API, cancel/retry, errors/audit, exports, assets/inzichten met versievaste paginering, health en acht Development-routes | Frontendkoppeling |
| Frontend | React/TypeScript/Vite-basis, layout, navigatie, API-client, sessiestatus en overzicht | Jobs, kaart, export, aanmelden en same-origin-hosting door ASP.NET Core |
| Beveiliging | Cookie-scheme, serverpolicies en CSRF voor de jobs-API | Lokale accounts, wachtwoordhashing en login/logout |
| Azure | Optioneel plan en voorbereide SQL Server-provider | Geen cloudimplementatie vereist voor lokale oplevering |

De assistent heeft na B05 **458 geslaagde tests, 0 mislukt en 1 overgeslagen** uitgevoerd (na de jobs-API waren dat er 419). De optionele live SQL Server-test is niet uitgevoerd; beide migratiemodellen en het SQL-script zijn wel offline gecontroleerd. De eerdere 231 tests vormen de historische baseline.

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

Lokale accounts krijgen gehashte wachtwoorden en server-side Analyst/Admin-rollen. Het doel is een HttpOnly-cookie met passende SameSite-/Secure-configuratie, beperkte sessieduur en CSRF-controle op mutaties. Geen hardcoded demowachtwoorden of willekeurige roleheaders. Een volledige lokale release moet ook buiten Development werken; proefroutes blijven daar afwezig.

## Build en oplevering

Backend: .NET 10. Frontend: React/TypeScript/Vite; concrete pakketten en lockfile volgen bij implementatie. CI bouwt beide en test backend, repositories, HTTP, autorisatie en browserflows. Een lokaal releaseartifact en start-/demohandleiding zijn het opleverdoel. Deployment naar Azure en Entra-integratie zijn geen acceptatie-eis.

[Scope](scope.md) · [API-contract](api-contract.md) · [Backendarchitectuur](../backend/docs/architectuur.md) · [Afrondingsplan](afrondingsplan.md)

**Geen KLIC en geen informatie voor graafveiligheid.**
