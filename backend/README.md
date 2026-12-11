# Backend

De backend van NetUnify verwerkt open elektriciteitskabeldata tot uniforme assets. B02 en B03 zijn lokaal gecontroleerd; de ontwikkelaar bevestigde op 7 december 2026 **144 geslaagde tests** en een gezamenlijke live controle van Liander, Enexis en Stedin. Zie [B03: drie bronnen](docs/b03-drie-bronnen.md) voor de afbakening en resultaten.

B04 is op 8 december 2026 gestart met een intern jobmodel, lokale singletonopslag, jobservice, claimen, een Liander-uitvoerder en lokale resultaatopslag via TryComplete/GetResult. De ontwikkelaar bevestigde de build en **231 geslaagde tests**. Op dat meetmoment was de uitvoerder nog niet gekoppeld aan een worker en maakten de Development-jobroutes alleen geheugenjobs. Dat is inmiddels vervangen door de duurzame keten hieronder. De actuele stand en het hervatpunt staan in [TODO](TODO.md) en [voortganglog](voortganglog.md).

**De lokale demo starten en beheren:** zie de [handleiding](../docs/handleiding.md). Dit document beschrijft de backend voor ontwikkelaars.

## B05-inzichten op 10 december 2026

GET /api/v1/assets levert begrensde, versievast gepagineerde GeoJSON van gepubliceerde snapshots met filters op operator, spanningsklasse, materiaal, WGS84-bbox en historische jobId. GET /api/v1/insights levert de kwaliteit van de volledige import, de mix van de gefilterde selectie en dichtheid binnen een expliciet RD-analysegebied. Beide vereisen Analyst/Admin. De assistent voerde de volledige suite uit: **458 geslaagd, 0 mislukt, 1 overgeslagen**; geen live bronaanroepen. Zie [B05](docs/b05-inzichten.md).

## B04-API op 10 december 2026

De assistent heeft de volledige suite uitgevoerd: **419 geslaagd, 0 mislukt, 1 overgeslagen**. De optionele live SQL Server-providercontracttest blijft zonder testserver overgeslagen. De 52 nieuwe API-controles gebruiken SQLite en vaste fixtures; geen live broncontrole.

Worker, drie bronuitvoerders en DurableJobService zijn gekoppeld aan EF Core/SQLite. De jobs-API geeft nu echte opgeslagen jobs terug en biedt catalogus, detail, cancel/retry, errors/audit en exports. [B04-API](docs/b04-api-export-audit.md) beschrijft de actuele routes, limieten en controles.

De API vereist Analyst/Admin voor lezen en Admin plus CSRF voor mutaties. Sinds features/i01-beveiliging zijn er lokale accounts met login/me/logout (zie [Lokale accounts](#lokale-accounts)). Zonder geldige sessie geeft de app 401. De app accepteert geen roleheaders als aanmelding; alleen de integratietests registreren binnen de testhost een testidentiteit.

De lokale Development-jobproef blijft beschikbaar; het vroegere fictieve overzicht is vervangen. GET /health/live en /health/ready zijn anoniem bereikbaar. B05 is daarna gebouwd; de volgende branch is features/frontend-basis.

Het doel blijft een lokale demo; [Azure](../docs/azure-deployment.md) is alleen een optioneel plan. [B04-uitvoering](docs/b04-uitvoering.md) en [B04-opslag](docs/b04-opslag.md) bewaren de eerdere bouwstappen.

## Databasebeheer

Voer vanuit de reporoot uit:

~~~powershell
dotnet tool restore
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --storage-action=migrate
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --storage-action=check
~~~

Deze acties stoppen zonder HTTP-server. Na het binnenhalen van een nieuwe migratie (zoals AddLocalUsers in I01) moet migrate opnieuw. Development gebruikt standaard data/netunify.db, buiten Git. Gewone startup migreert niet automatisch; de worker weigert te starten met openstaande migraties. Voer migrate dus vóór de eerste gewone start uit. Buiten Development moet Storage:Provider=Sqlite met een expliciete Storage:ConnectionString worden ingesteld voor de lokale demo; het startprofiel van het releaseartifact doet dat (zie [Releaseartifact en startprofiel](#releaseartifact-en-startprofiel)). SQL Server blijft optioneel.

## Lokale accounts

Er bestaat **geen standaardaccount en geen standaardwachtwoord**. Maak na migrate zelf demoaccounts aan, vanuit de reporoot en zonder draaiende HTTP-server:

~~~powershell
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --account-action=create --account-user=beheerder --account-role=Admin
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --account-action=create --account-user=analist --account-role=Analyst
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --account-action=list
~~~

Het wachtwoord wordt twee keer verborgen gevraagd en nooit als argument meegegeven (shellgeschiedenis). Bij omgeleide invoer geldt de eerste regel van stdin, gelezen als UTF-8; een BOM (zoals Windows PowerShell 5.1 bij een pipe toevoegt) wordt genegeerd. Eisen: 12–128 tekens, minstens vijf verschillende tekens, zonder de gebruikersnaam. Gebruikersnamen: 3–64 tekens, kleine letters, cijfers, punt, streepje of underscore (invoer wordt naar kleine letters omgezet). Bewaar de wachtwoorden zelf, bijvoorbeeld in een wachtwoordmanager; ze staan alleen als hash (ASP.NET Core Identity PasswordHasher, PBKDF2) in de database.

| Actie | Effect |
| --- | --- |
| create | Nieuw account met --account-user en --account-role (Analyst of Admin) |
| set-password | Nieuw wachtwoord; heft een blokkade op en beëindigt bestaande sessies |
| set-role | Andere rol; beëindigt bestaande sessies |
| disable / enable | Account uit- of inschakelen; uitschakelen beëindigt sessies |
| unlock | Heft de tijdelijke blokkade na mislukte pogingen op |
| list | Naam, rol, status en eventuele blokkade; nooit hashes |

Sessies en grenzen:

- POST /api/v1/auth/login (anoniem, met CSRF-token) zet de cookie NetUnify.Session: HttpOnly, SameSite=Strict, Secure buiten Development, 30 minuten absoluut zonder verlenging. GET /auth/me geeft naam en rol; POST /auth/logout (met CSRF) beëindigt alle sessies van het account, ook gekopieerde cookies.
- Iedere aanvraag controleert of het account nog actief is en of beveiligingsstempel en rol nog kloppen. Wachtwoord-, rol- en statuswijzigingen werken dus direct.
- Onbekend account, onjuist wachtwoord, uitgeschakeld en geblokkeerd geven allemaal 401 INVALID_CREDENTIALS, met vergelijkbare rekentijd. Na 5 mislukte pogingen is het account 15 minuten geblokkeerd; per IP-adres zijn 10 loginverzoeken per minuut toegestaan (daarboven 429 TOO_MANY_ATTEMPTS met Retry-After). Instelbaar onder Auth: MaxFailedAttempts, LockoutMinutes, LoginAttemptsPerMinute.
- Het CSRF-token is aan de identiteit gebonden: haal na aanmelden of afmelden een nieuw token op (de frontend doet dat zelf).

## Lokaal starten en testen

Voer vanuit de reporoot uit met een .NET 10 SDK:

```powershell
dotnet build backend/NetUnify.Api/NetUnify.Api.csproj
dotnet test backend/NetUnify.Api.Tests/NetUnify.Api.Tests.csproj
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http
```

Het HTTP-profiel gebruikt `http://localhost:5216` en Development. Vanuit de repo is SDK 10.0.400 geselecteerd. GET `/api/v1/jobs` leest echte opgeslagen jobs en vereist een geldige sessie; zonder aanmelding is 401 correct. De fictieve jobs worden niet meer door deze route geleverd. Stop de API met `Ctrl+C`.

Voor Stedin moeten de vijf samenhangende bestanden `Middenspanningsverbindingen.shp`, `.shx`, `.dbf`, `.prj` en `.cpg` lokaal in `data/stedin/` onder de reporoot staan. Gebruik de [officiële Stedin-download](https://www.stedin.net/zakelijk/open-data/liggingsdata-kabels-en-leidingen). De connector leest de uitgepakte bestanden; hij downloadt of pakt niets uit. `/data/` is uitgesloten via `.gitignore`. De gecontroleerde PRJ beschrijft RD New en de CPG vermeldt UTF-8. De benodigde bestanden en snapshotcontrole staan in [B03](docs/b03-drie-bronnen.md).

## Frontend op dezelfde origin

De API serveert de gebouwde frontend zelf (Http/FrontendHosting.cs), zodat cookie, CSRF en API zonder CORS samenwerken:

- **Map:** Frontend:DistPath wijst naar de gebouwde frontend en moet index.html bevatten, anders weigert de API te starten. Zonder instelling gebruikt alleen Development ../../frontend/dist (dus frontend/dist) als die bestaat; buiten Development wordt dan geen frontend geserveerd. De map is een buildresultaat buiten Git; bronbestanden, database en sleutels staan er nooit in.
- **Routes:** bestanden uit de map; onder /assets met lange immutable caching (namen met hash), al het andere met no-cache. Onbekende GET/HEAD-paden krijgen index.html (SPA-routes zoals /kaart of /jobs/{id}). /api, /health, /dev en /openapi krijgen nooit index.html maar hun eigen 404 (bij /api en /health als Problem Details); andere methoden geven 404. De pagina zelf is openbaar; gegevens blijven achter aanmelding.
- **Beveiligingskoppen** op iedere response: Content-Security-Policy, X-Content-Type-Options nosniff, X-Frame-Options DENY, Referrer-Policy strict-origin-when-cross-origin, Permissions-Policy en Cross-Origin-Opener-Policy. De CSP staat alleen eigen scripts toe, plus 'wasm-unsafe-eval' omdat de ArcGIS-kaart WebAssembly nodig heeft (geen JavaScript-eval, geen inline-scripts). Inline-stijlen zijn nodig voor de ArcGIS-componenten. De enige externe bron is tile.openstreetmap.org (achtergrondtegels); frame-ancestors 'none'.

Lokaal: npm run build in frontend/ en daarna de API met het http-profiel; de app staat dan op http://localhost:5216.

**Browsertesthost (backend/NetUnify.E2EHost).** Alleen voor npm run e2e (zie [frontend/README](../frontend/README.md#integratie-en-browsertests-featuresb01-integratie-f08)). Start de echte API in **Production** via WebApplicationFactory op https://localhost:5288 met een eigen tijdelijk certificaat, een tijdelijke SQLite-database en sleutelmap onder %TEMP%\NetUnify.E2E (na afloop verwijderd, oude runs na twee uur opgeruimd), en twee accounts met wachtwoorden uit de omgeving (NETUNIFY_E2E_ADMIN_PASSWORD, NETUNIFY_E2E_ANALYST_PASSWORD; Playwright maakt ze per run willekeurig). De Liander- en Enexis-HTTP-clients krijgen vaste antwoorden (FixtureSources.cs; Liander slaagt en blijft bij de tweede aanroep hangen voor de annuleertest, Enexis faalt eerst met 503 voor de retrytest) en Stedin leest een tijdelijk gegenereerde shapefile. Dit is **geen live broncontrole**. De host raakt data/ en de demodatabase niet aan en is geen onderdeel van de app.

## Releaseartifact en startprofiel

Sinds features/i02-ci-demo bouwt één script een lokaal releaseartifact. Vanuit de reporoot, met de SDK uit global.json (10.0.400) en Node 24:

~~~powershell
powershell -ExecutionPolicy Bypass -File scripts\release.ps1
~~~

Het script voert npm ci (zonder installatiescripts) en npm run build uit, publiceert backend/NetUnify.Api in Release (framework-dependent, zonder apphost, waarschuwingen als fout) en stelt artifacts\netunify-&lt;versie&gt;\ samen. artifacts/ staat in .gitignore. Het roept geen Git en geen bronnen aan en draait geen tests (dat doet CI).

| Onderdeel | Inhoud |
| --- | --- |
| app\ | Gepubliceerde API met appsettings.json; appsettings.Development.json wordt bewust niet gepubliceerd |
| frontend\ | Gebouwde frontend (dist), inclusief zelf gehoste ArcGIS-assets |
| netunify.ps1 | Startprofiel en beheer: migrate, check, account, start |
| LEESMIJ.md | Korte gebruiksaanwijzing voor wie alleen het artifact heeft |
| release-manifest.json | Versie, bronrevisie (via SourceLink uit de checkout), SDK-, Node- en npm-versie en SHA-256 per bestand |

Naast de map staan netunify-&lt;versie&gt;.zip en een .sha256-bestand. Het script weigert te publiceren als er een database, sleutel (key-*.xml), bronbestand (.shp/.shx/.dbf/.prj/.cpg), certificaat, .env, Development-/Local-instellingen, node_modules of een test-/E2E-assembly in het artifact staat.

**Startprofiel.** netunify.ps1 zet alleen voor het eigen proces: ASPNETCORE_ENVIRONMENT=Production, Storage:Provider=Sqlite, Storage:ConnectionString naar &lt;DataDir&gt;\netunify.db, Api:KeyRingPath naar &lt;DataDir&gt;\keys, Frontend:DistPath naar frontend\ en Worker:StedinShapefilePath naar &lt;DataDir&gt;\stedin\Middenspanningsverbindingen.shp (of -StedinShapefile). Daarna worden de oude waarden teruggezet. -DataDir is verplicht en moet buiten de releasemap liggen. De app luistert op https://localhost:7443 (-Port); zonder eigen certificaat gebruikt Kestrel het ASP.NET Core-ontwikkelcertificaat (dotnet dev-certs https --trust). HTTPS is nodig: buiten Development zijn sessie- en CSRF-cookie altijd Secure.

~~~powershell
cd artifacts\netunify-0.1.0
.\netunify.ps1 migrate -DataDir D:\NetUnifyData
.\netunify.ps1 account -DataDir D:\NetUnifyData -AccountAction create -User beheerder -Role Admin
.\netunify.ps1 start -DataDir D:\NetUnifyData
~~~

Het wachtwoord wordt verborgen gevraagd of komt via een pipe in dezelfde PowerShell-sessie; als argument weigert het script het. Start vóór migrate weigert (de worker controleert openstaande migraties). Een herstart met dezelfde -DataDir behoudt jobs, publicaties, accounts en sleutelring, dus ook lopende sessies.

**Rooktest van het artifact.** scripts\smoke-release.ps1 -ReleaseDir artifacts\netunify-0.1.0 doorloopt met een tijdelijke datamap onder %TEMP%: check en start vóór migrate falen, migrate (twee keer), accounts met willekeurige wachtwoorden via de beheeropdracht, start in Production over HTTPS, frontend met CSP, SPA-route, /dev en /openapi 404, 401 zonder sessie en met roleheaders, onjuist wachtwoord, cookievlaggen, Analyst 403 op een import, Admin zonder CSRF 400, harde stop en herstart (dezelfde sessie blijft geldig), afmelden en check van de opgeslagen toestand. Met -StedinShapefile start het daarnaast een echte Stedin-import uit lokale bestanden (geen netwerk) en controleert die na de herstart. Liander- en Enexis-imports start de rooktest nooit, omdat die live bronnen bevragen. Het HTTPS-certificaat moet vertrouwd zijn.

**CI.** .github/workflows/ci.yml draait op GitHub Actions (windows-latest) bij pushes naar develop, main en features/**, bij pull requests naar develop en main en handmatig. Jobs: backend (restore met NuGet-audit, Release-build met waarschuwingen als fout, tests), frontend (npm ci, typecheck, Vitest, build, npm audit), e2e (npm run e2e op een eigen runner, dus niet tegelijk met de backendsuite) en release (scripts\release.ps1, rooktest zonder import en upload van zip, .sha256 en manifest). Geen geheimen, alleen leesrechten op de repo, geen live bronnen.

## Development-routes

| Bron | Samenvatting | Rechtstreeks GeoJSON | Bevestigd aantal |
| --- | --- | --- | ---: |
| Liander | `/dev/liander/sample` | `/dev/liander/geojson` | 23 |
| Enexis | `/dev/enexis/sample` | `/dev/enexis/geojson` | 18 |
| Stedin | `/dev/stedin/sample` | `/dev/stedin/geojson` | 3 |

Alle zes bronroutes staan in `Program.cs` binnen de Development-controle. Samenvattingen bevatten mappingversie, tellingen, balans en afkeurmeldingen. Liander toont daarnaast `coordinateSamples` en `geoJson`; Enexis en Stedin tonen `assetSamples`, Stedin ook `snapshotId`. De GeoJSON-routes leveren een `FeatureCollection` met `application/geo+json`. Per geaccepteerde asset ontstaat één MultiLineString-feature met asset-ID en de properties `sourceRecordId`, `operator` en `sourceDataset`.

Liander en Enexis voeren per routeaanroep opnieuw een live query uit met een vaste bbox. Stedin leest per aanroep maximaal drie actieve records en berekent eerst de hash van alle vijf bestanden opnieuw; dat leest ongeveer 806 MB en kan langer duren. Er is geen hashcache. Assets krijgen per verwerking nieuwe GUID's, met een vast voorbeeld-job-ID per bron. Resultaten bestaan in geheugen.

## Development-jobproef

B04 biedt twee uitsluitend in Development beschikbare routes voor de duurzame lokale jobproef:

| Methode en route | Gedrag |
| --- | --- |
| POST /dev/jobs/sample | Bewaart een echte Liander-LS-poging, wekt de worker en retourneert 201 met Location en de geaccepteerde queued-status |
| GET /dev/jobs/{jobId:guid} | Leest de actuele opgeslagen status, tijden, tellingen en veilige foutcode; onbekende ID geeft 404 |

**POST doet nu echt een live Liander-bronaanroep via de worker.** Het antwoord wacht niet op de import. Een direct volgend GET kan al running, succeeded of failed tonen. Bij succes bewaart de repository resultaat en publicatie; een bronfout wordt geen lege succesvolle import. De zes bestaande bronproefroutes blijven zelfstandige aanroepen en publiceren geen jobs.

~~~powershell
$created = Invoke-RestMethod -Method Post -Uri 'http://localhost:5216/dev/jobs/sample'
Invoke-RestMethod -Uri ('http://localhost:5216/dev/jobs/' + $created.jobId)
~~~

Herhaal GET om de eindstatus te zien. Gestopte API en herstart met dezelfde database behouden de job. Worker:Enabled=false is alleen een expliciete diagnose-/testconfiguratie: nieuwe jobs blijven dan wachten. GET /api/v1/jobs is inmiddels de beveiligde, echte jobs-API; na aanmelden toont de frontend dezelfde jobs.

De assistent controleerde automatisch in aparte API-processen: POST 201 met Location, duurzame GET na herstart, onbekend 404, beide routes in Production 404, en herstel van een verlopen claim met WORKER_INTERRUPTED. Daarbij stond de worker uit bij de HTTP-aanmaaktest en waren er geen uitvoerbare bronjobs bij de hersteltest; er zijn geen live bronaanroepen gedaan.

## GeoJSON controleren

Laat de API draaien en voer in een tweede PowerShell-terminal uit. Vervang `stedin` eventueel door `liander` of `enexis`:

```powershell
$response = Invoke-WebRequest -Uri 'http://localhost:5216/dev/stedin/geojson'
$jsonText = if ($response.Content -is [byte[]]) {
    [System.Text.Encoding]::UTF8.GetString($response.Content)
} else {
    [string]$response.Content
}
$geoJson = ConvertFrom-Json -InputObject $jsonText
[pscustomobject]@{
    StatusCode = $response.StatusCode
    ContentType = $response.Headers['Content-Type'] -join ', '
    Type = $geoJson.type
    FeatureCount = @($geoJson.features | Where-Object { $null -ne $_ }).Count
    Operators = (@($geoJson.features.properties.operator | Sort-Object -Unique) -join ', ')
}
```

De ontwikkelaar bevestigde voor alle drie de bronnen HTTP 200 en GeoJSON-uitvoer, en vervolgens gezamenlijk 23/18/3 features bij evenveel geaccepteerde assets. Dit zijn meetmomenten; live brondata kan veranderen. De automatische tests gebruiken vaste HTTP-antwoorden en tijdelijke shapefile-fixtures, zonder live bronaanroepen. Er zijn automatische proces-/HTTP-controles voor de Development-jobroutes; de bronroutes blijven afzonderlijke historische live controles en vaste connector-/processortests.

## Grenzen en vervolg

Intern: RD New (`EPSG:28992`), NetTopologySuite 2.6.0 en MultiLineString. Voor GeoJSON maakt ProjNET 2.1.0 een afzonderlijke geometriekopie met SRID 4326, lengtegraad vóór breedtegraad. De zevenparameterbenadering is geen volledige RDNAPTRANS. Eén NSGI-referentiepunt is gecontroleerd binnen een voorlopige tolerantie van 0.00001 graad per as; nauwkeurigheid over het hele gebied is niet aangetoond.

B04 levert duurzame jobuitvoering, retry, export en audit. Databaseopslag, worker en de echte jobs-API met paginering, HTTP-cancel/retry, exports en auditweergave zijn gebouwd. B05 voegt de assets-/inzichten-API toe, I01 de lokale accounts met login, B01 de frontend op dezelfde origin en I02 de CI-workflow en het releaseartifact. De eerste CI-run op GitHub is groen bevestigd en de [handleiding](../docs/handleiding.md) is geschreven (I03). Het [demodraaiboek](../docs/demo.md) en scripts/demo-voorbereiden.ps1 leveren het backendbewijs voor de demo (I04). Dat script is op 11 december 2026 met live Liander- en Enexis-imports uitgevoerd. B06 voegt de gebiedsimport toe: drie gebiedsprofielen, een WGS84-bbox bij POST /jobs, een omsluitend RD-kader tot 25 km², telling en paginering bij ArcGIS en een sequentiële Stedin-lezing, met SELECTION_TOO_LARGE boven 5000 lijnen. Zie het [API-contract](../docs/api-contract.md#broncatalogus-en-importinvoer). De demonstratie zelf en de externe D03-review blijven open. Azure App Service en Azure SQL zijn alleen optionele migratievoorstellen. De Stedin-bestandshash identificeert de exacte bestandsversie; alleen een geslaagde jobpublicatie levert een opgeslagen dataset-snapshot op.

## Documentatie

- [TODO](TODO.md) en [voortganglog](voortganglog.md).
- [B01: jobsproef](docs/b01-jobsproef.md), [B02-afronding](docs/b02-afronding.md) en [B03: drie bronnen](docs/b03-drie-bronnen.md).
- [B04-opslag](docs/b04-opslag.md), [B04-uitvoering](docs/b04-uitvoering.md), [B04-API](docs/b04-api-export-audit.md) en [B05-inzichten](docs/b05-inzichten.md).
- [Datasheet](docs/datasheet.md), [architectuur](docs/architectuur.md), [bestandsschets](docs/bestandsschets.md) en [gegevensoverzicht](docs/gegevensoverzicht.md).
- [Gedeeld API-contract](../docs/api-contract.md) en [scope](../docs/scope.md).

**Geen KLIC en geen informatie voor graafveiligheid.** Bron voor de opdracht: aangeleverde Educom-casus NetUnify, p. 1–2.
