# Technische opzet NetUnify

**Bouwontwerp van 10 december 2026.** De onderstaande doelarchitectuur is nog niet volledig geïmplementeerd. De [scope](scope.md), het [API-contract](api-contract.md) en de [backendarchitectuur](../backend/docs/architectuur.md) vormen samen de bouwbasis.

## Samenhang

~~~mermaid
flowchart LR
    UI[React / TypeScript / ArcGIS] -->|zelfde origin| API[ASP.NET Core API]
    API --> S[Job-, asset-, inzicht- en exportservices]
    S --> DB[(Duurzame database)]
    API -->|weksignaal na opgeslagen opdracht| W[BackgroundService]
    W -->|claim met lease en revisie| DB
    W --> E[Uitvoerder per bron]
    E --> C[Liander / Enexis / Stedin connector]
    C --> P[Mapping, validatie en quarantaine]
    P --> E
    E --> W
    W -->|resultaat en publicatie in transactie| DB
    ID[Entra ID] --> UI
    ID --> API
~~~

Dezelfde applicatie serveert de gebouwde frontend en de API. Een SPA-fallback mag API-, auth- en health-routes niet naar HTML omleiden. In ontwikkeling gebruikt de frontend een expliciete Vite-proxy naar de lokale API.

## Huidig tegenover te bouwen

| Onderdeel | Aanwezig | Nog te bouwen |
| --- | --- | --- |
| Bronnen | Connectors, processors, RD-mapping, WGS84-GeoJSON | Opdrachtgestuurde uitvoering voor alle drie profielen |
| Jobs | Model, geheugenopslag, TryStart, TryComplete, GetResult, Liander-uitvoerder | Duurzame repositories, herstel, aanvragen, worker en audit |
| HTTP | Fictief GET /api/v1/jobs en acht Development-routes | Publieke doelroutes en beveiliging |
| Frontend | Documentatie | Applicatie, kaart, schermen, aanmelden en integratie |
| Azure | Onderzocht demoprofiel | Accountbevestiging, voorzieningen, uitrol en echte controles |

De assistent voerde de baseline op 10 december uit: 231 geslaagd, 0 mislukt, 0 overgeslagen. Bronaanroepen zijn hierbij nagebootst.

## Grenzen tussen verantwoordelijkheden

- Controllers/minimal endpoints verzorgen HTTP, invoervalidatie, autorisatie en DTO's.
- Services behandelen use-cases. Externe callers krijgen DTO's; zij muteren geen opgeslagen jobobjecten.
- Repositories verzorgen transacties, versiecontrole, claims en snapshots.
- Een uitvoerder haalt data op en produceert een ImportResult; hij publiceert niets zelfstandig.
- De worker claimt, voert uit en laat status/resultaat/publicatie transactioneel afsluiten.
- De frontend vraagt uitsluitend de NetUnify-API om assets en bronmetadata; hij importeert zelf geen shapefiles of ArcGIS-bronrecords.

De bestaande geheugenopslag blijft bruikbaar als testadapter, maar is geen deploymentdatabase.

## Hosting en stilstand

Het eerste Azure-doel is een kleine demo met één app en externe duurzame database; zie [Azure-deployment](azure-deployment.md). Een gratis host mag stilvallen. Een job wordt daarom vóór 202 opgeslagen; een lokaal kanaal is slechts een weksignaal. Bij opstart worden wachtende jobs en verlopen claims onderzocht.

Er is geen onvoorwaardelijke 24/7-garantie. Een slapende gratis host verwerkt jobs pas wanneer de applicatie weer draait. Een behoefte aan continu beschikbare verwerking vereist een apart goedgekeurd hostingprofiel.

## Build en oplevering

De backend blijft op .NET 10. De frontend gebruikt de aanwezige Node 24-omgeving; concrete pakketversies en lockfile worden in de frontendbranch vastgelegd. CI bouwt beide en test backend, repositories, HTTP, autorisatie en belangrijke browserflows. Deployment volgt pas vanaf main na controles en de door de ontwikkelaar uitgevoerde merge.

De casusgrens blijft zichtbaar: **geen KLIC en geen informatie voor graafveiligheid**.
