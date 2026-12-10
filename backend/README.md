# Backend

De backend van NetUnify verwerkt open elektriciteitskabeldata tot uniforme assets. B02 en B03 zijn lokaal gecontroleerd; de ontwikkelaar bevestigde op 7 december 2026 **144 geslaagde tests** en een gezamenlijke live controle van Liander, Enexis en Stedin. Zie [B03: drie bronnen](docs/b03-drie-bronnen.md) voor de afbakening en resultaten.

B04 is op 8 december 2026 gestart met een intern jobmodel, lokale singletonopslag, jobservice, claimen, een Liander-uitvoerder en lokale resultaatopslag via TryComplete/GetResult. De ontwikkelaar bevestigde de build en **231 geslaagde tests**. De uitvoerder is nog niet gekoppeld aan een uitvoeringslaag of worker; de Development-jobroutes maken en lezen alleen wachtende jobs. De actuele stand en het hervatpunt staan in [TODO](TODO.md) en [voortganglog](voortganglog.md).

## Opslagbasis op 10 december 2026

De assistent heeft de opslagbasis gebouwd en gecontroleerd: **305 geslaagd, 0 mislukt, 1 overgeslagen**. Dit bevat de oorspronkelijke 231 tests en 74 nieuwe geslaagde controles. Eén optionele live SQL Server-providercontracttest is niet uitgevoerd zonder aparte server. Er zijn geen live bronaanroepen herhaald.

De volledige backend en frontend worden afgebouwd voor een **lokale demo met SQLite en lokale gebruikersrollen**. Azure is alleen een [optioneel migratieplan](../docs/azure-deployment.md); een abonnement is niet vereist. De duurzame repository is geregistreerd, maar de bestaande HTTP-proefroutes gebruiken nog geheugenopslag. De volgende branch is features/b04-uitvoering.

Zie [B04-opslag](docs/b04-opslag.md) voor schema, claims, transacties, limieten en testbewijs; [architectuur](docs/architectuur.md), [API-contract](../docs/api-contract.md) en [afrondingsplan](../docs/afrondingsplan.md) beschrijven het vervolg.

## Databasebeheer

Voer vanuit de reporoot uit:

~~~powershell
dotnet tool restore
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --storage-action=migrate
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --storage-action=check
~~~

Deze acties stoppen zonder HTTP-server. Development gebruikt standaard data/netunify.db, buiten Git. Gewone startup migreert niet automatisch. Buiten Development moet Storage:Provider=Sqlite met een expliciete Storage:ConnectionString worden ingesteld voor de lokale demo; de latere opleverhandleiding levert het definitieve startprofiel. SQL Server blijft optioneel.

## Lokaal starten en testen

Voer vanuit de reporoot uit met een .NET 10 SDK:

```powershell
dotnet build backend/NetUnify.Api/NetUnify.Api.csproj
dotnet test backend/NetUnify.Api.Tests/NetUnify.Api.Tests.csproj
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http
```

Het HTTP-profiel gebruikt `http://localhost:5216` en Development. Vanuit de repo is SDK 10.0.400 geselecteerd. GET `/api/v1/jobs` levert drie fictieve jobs; deze zijn onafhankelijk van de bronverwerking. Stop de API met `Ctrl+C`.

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

B04 biedt daarnaast twee routes voor het lokale jobmodel en de singletonopslag:

| Methode en route | Gedrag |
| --- | --- |
| POST `/dev/jobs/sample` | Maakt een Queued-job aan voor Liander / Liander_Open_Data_Elektra/112; 201 met job-ID, status en Location |
| GET `/dev/jobs/{jobId:guid}` | Geeft de gevonden jobgegevens terug, of 404 bij een onbekende ID |

Beide routes staan uitsluitend binnen Development. De ontwikkelaar bevestigde op 8 december 2026 een geslaagde build en handmatig 201 met Location, terugvinden van dezelfde queued-job met de juiste brongegevens, UTC-aanmaaktijd en null voor starttijd, eindtijd en RetryOf. Een onbekend nul-GUID gaf 404. Automatische HTTP-integratietests zijn voor deze proef niet toegevoegd.

Deze proef bewaart jobs alleen in het geheugen van één draaiend API-proces. Er wordt geen bronquery of verwerking gestart; de job blijft Queued. GET `/api/v1/jobs` blijft het afzonderlijke fictieve overzicht. De duurzame repository bestaat inmiddels afzonderlijk; koppeling aan deze HTTP-keten, worker, uitvoering, herstel, export en audit volgen later. Zie [TODO](TODO.md) en [voortganglog](voortganglog.md) voor de afzonderlijke B04-model- en servicestappen.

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

De ontwikkelaar bevestigde voor alle drie de bronnen HTTP 200 en GeoJSON-uitvoer, en vervolgens gezamenlijk 23/18/3 features bij evenveel geaccepteerde assets. Dit zijn meetmomenten; live brondata kan veranderen. De automatische tests gebruiken vaste HTTP-antwoorden en tijdelijke shapefile-fixtures, zonder live bronaanroepen. Er zijn nog geen automatische HTTP-integratietests voor de ontwikkelroutes.

## Grenzen en vervolg

Intern: RD New (`EPSG:28992`), NetTopologySuite 2.6.0 en MultiLineString. Voor GeoJSON maakt ProjNET 2.1.0 een afzonderlijke geometriekopie met SRID 4326, lengtegraad vóór breedtegraad. De zevenparameterbenadering is geen volledige RDNAPTRANS. Eén NSGI-referentiepunt is gecontroleerd binnen een voorlopige tolerantie van 0.00001 graad per as; nauwkeurigheid over het hele gebied is niet aangetoond.

B04 omvat verdere jobuitvoering, retry, export en audit. Databaseopslag is gebouwd; workerintegratie, paginering, publieke assets-API, rollen, pipeline, frontendkoppeling en volledige D03-review blijven open. Azure App Service en Azure SQL zijn alleen optionele migratievoorstellen. De Stedin-bestandshash geeft herleidbaarheid binnen een exacte bestandsversie, geen duurzame gepubliceerde dataset.

## Documentatie

- [TODO](TODO.md) en [voortganglog](voortganglog.md).
- [B01: jobsproef](docs/b01-jobsproef.md), [B02-afronding](docs/b02-afronding.md) en [B03: drie bronnen](docs/b03-drie-bronnen.md).
- [Datasheet](docs/datasheet.md), [architectuur](docs/architectuur.md), [bestandsschets](docs/bestandsschets.md) en [gegevensoverzicht](docs/gegevensoverzicht.md).
- [Gedeeld API-contract](../docs/api-contract.md) en [scope](../docs/scope.md).

**Geen KLIC en geen informatie voor graafveiligheid.** Bron voor de opdracht: aangeleverde Educom-casus NetUnify, p. 1–2.
