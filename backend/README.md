# Backend

De backend van NetUnify verwerkt open elektriciteitskabeldata tot uniforme assets. B02 en B03 zijn lokaal gecontroleerd; de ontwikkelaar bevestigde op 7 december 2026 **144 geslaagde tests** en een gezamenlijke live controle van Liander, Enexis en Stedin. Zie [B03: drie bronnen](docs/b03-drie-bronnen.md) voor de afbakening en resultaten.

B04 is op 8 december 2026 gestart met een intern jobmodel, lokale singletonopslag, jobservice, claimen, een Liander-uitvoerder en lokale resultaatopslag via TryComplete/GetResult. De ontwikkelaar bevestigde de build en **231 geslaagde tests**. Op dat meetmoment was de uitvoerder nog niet gekoppeld aan een worker en maakten de Development-jobroutes alleen geheugenjobs. Dat is inmiddels vervangen door de duurzame keten hieronder. De actuele stand en het hervatpunt staan in [TODO](TODO.md) en [voortganglog](voortganglog.md).

## B05-inzichten op 10 december 2026

GET /api/v1/assets levert begrensde, versievast gepagineerde GeoJSON van gepubliceerde snapshots met filters op operator, spanningsklasse, materiaal, WGS84-bbox en historische jobId. GET /api/v1/insights levert de kwaliteit van de volledige import, de mix van de gefilterde selectie en dichtheid binnen een expliciet RD-analysegebied. Beide vereisen Analyst/Admin. De assistent voerde de volledige suite uit: **458 geslaagd, 0 mislukt, 1 overgeslagen**; geen live bronaanroepen. Zie [B05](docs/b05-inzichten.md).

## B04-API op 10 december 2026

De assistent heeft de volledige suite uitgevoerd: **419 geslaagd, 0 mislukt, 1 overgeslagen**. De optionele live SQL Server-providercontracttest blijft zonder testserver overgeslagen. De 52 nieuwe API-controles gebruiken SQLite en vaste fixtures; geen live broncontrole.

Worker, drie bronuitvoerders en DurableJobService zijn gekoppeld aan EF Core/SQLite. De jobs-API geeft nu echte opgeslagen jobs terug en biedt catalogus, detail, cancel/retry, errors/audit en exports. [B04-API](docs/b04-api-export-audit.md) beschrijft de actuele routes, limieten en controles.

De API vereist Analyst/Admin voor lezen en Admin plus CSRF voor mutaties. Cookie-authenticatie en serverpolicies zijn aangesloten; lokale accounts en login volgen in I01. Zonder geldige sessie geeft de gewone app dus 401. Alleen de testhost voegt testidentiteiten toe; de app accepteert geen roleheaders als aanmelding.

De lokale Development-jobproef blijft beschikbaar; het vroegere fictieve overzicht is vervangen. GET /health/live en /health/ready zijn anoniem bereikbaar. B05 is daarna gebouwd; de volgende branch is features/frontend-basis.

Het doel blijft een lokale demo; [Azure](../docs/azure-deployment.md) is alleen een optioneel plan. [B04-uitvoering](docs/b04-uitvoering.md) en [B04-opslag](docs/b04-opslag.md) bewaren de eerdere bouwstappen.

## Databasebeheer

Voer vanuit de reporoot uit:

~~~powershell
dotnet tool restore
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --storage-action=migrate
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --storage-action=check
~~~

Deze acties stoppen zonder HTTP-server. Development gebruikt standaard data/netunify.db, buiten Git. Gewone startup migreert niet automatisch; de worker weigert te starten met openstaande migraties. Voer migrate dus vóór de eerste gewone start uit. Buiten Development moet Storage:Provider=Sqlite met een expliciete Storage:ConnectionString worden ingesteld voor de lokale demo; de latere opleverhandleiding levert het definitieve startprofiel. SQL Server blijft optioneel.

## Lokaal starten en testen

Voer vanuit de reporoot uit met een .NET 10 SDK:

```powershell
dotnet build backend/NetUnify.Api/NetUnify.Api.csproj
dotnet test backend/NetUnify.Api.Tests/NetUnify.Api.Tests.csproj
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http
```

Het HTTP-profiel gebruikt `http://localhost:5216` en Development. Vanuit de repo is SDK 10.0.400 geselecteerd. GET `/api/v1/jobs` leest echte opgeslagen jobs en vereist een geldige sessie; zonder aanmelding is 401 nu correct. De fictieve jobs worden niet meer door deze route geleverd. Stop de API met `Ctrl+C`.

Voor Stedin moeten de vijf samenhangende bestanden `Middenspanningsverbindingen.shp`, `.shx`, `.dbf`, `.prj` en `.cpg` lokaal in `data/stedin/` onder de reporoot staan. Gebruik de [officiële Stedin-download](https://www.stedin.net/zakelijk/open-data/liggingsdata-kabels-en-leidingen). De connector leest de uitgepakte bestanden; hij downloadt of pakt niets uit. `/data/` is uitgesloten via `.gitignore`. De gecontroleerde PRJ beschrijft RD New en de CPG vermeldt UTF-8. De benodigde bestanden en snapshotcontrole staan in [B03](docs/b03-drie-bronnen.md).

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

Herhaal GET om de eindstatus te zien. Gestopte API en herstart met dezelfde database behouden de job. Worker:Enabled=false is alleen een expliciete diagnose-/testconfiguratie: nieuwe jobs blijven dan wachten. GET /api/v1/jobs is inmiddels de beveiligde, echte jobs-API. Gebruik de Development-GET voor deze lokale proef zolang login nog niet gebouwd is.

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

B04 levert duurzame jobuitvoering, retry, export en audit. Databaseopslag, worker en de echte jobs-API met paginering, HTTP-cancel/retry, exports en auditweergave zijn gebouwd. B05 voegt de assets-/inzichten-API toe. Lokale accounts/login, pipeline, frontend en externe D03-review blijven open. De serverpolicies en CSRF-grens bestaan al; de gebruikersvoorziening volgt later. Azure App Service en Azure SQL zijn alleen optionele migratievoorstellen. De Stedin-bestandshash identificeert de exacte bestandsversie; alleen een geslaagde jobpublicatie levert een opgeslagen dataset-snapshot op.

## Documentatie

- [TODO](TODO.md) en [voortganglog](voortganglog.md).
- [B01: jobsproef](docs/b01-jobsproef.md), [B02-afronding](docs/b02-afronding.md) en [B03: drie bronnen](docs/b03-drie-bronnen.md).
- [B04-opslag](docs/b04-opslag.md), [B04-uitvoering](docs/b04-uitvoering.md), [B04-API](docs/b04-api-export-audit.md) en [B05-inzichten](docs/b05-inzichten.md).
- [Datasheet](docs/datasheet.md), [architectuur](docs/architectuur.md), [bestandsschets](docs/bestandsschets.md) en [gegevensoverzicht](docs/gegevensoverzicht.md).
- [Gedeeld API-contract](../docs/api-contract.md) en [scope](../docs/scope.md).

**Geen KLIC en geen informatie voor graafveiligheid.** Bron voor de opdracht: aangeleverde Educom-casus NetUnify, p. 1–2.
