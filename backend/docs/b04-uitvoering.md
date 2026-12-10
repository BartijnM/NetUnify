# B04 — Duurzame uitvoering

## Status — 10 december 2026

Dit document bewaart het meetmoment van de uitvoeringsbranch (367 geslaagde tests). De latere [API-branch](b04-api-export-audit.md) heeft inmiddels de fictieve publieke jobs vervangen en cancel/retry, exports en auditweergave aangesloten. Vermeldingen van nog te bouwen API-routes hieronder zijn historisch.

Deze branch sluit de [opslagbasis](b04-opslag.md) aan op een BackgroundService, drie bronuitvoerders en DurableJobService. De assistent heeft de volledige suite uitgevoerd: **367 geslaagd, 0 mislukt, 1 overgeslagen (368 totaal)**. De 305 bestaande geslaagde tests blijven slagen; 62 nieuwe uitvoeringsgevallen slagen. De optionele live SQL Server-providercontracttest blijft overgeslagen zonder aparte server.

De controles gebruiken echte tijdelijke SQLite-databases, vaste HTTP-antwoorden en tijdelijke shapefiles. Er zijn **geen live bronaanroepen** gedaan en geen cloudvoorzieningen aangemaakt. Historische live aantallen 23/18/3 zijn niet opnieuw bevestigd.

## Gebouwd

- ImportWorker maakt per poging een DI-scope, herstelt verlopen claims en claimt de volgende wachtende job.
- DurableJobService slaat een opdracht/retry eerst op en geeft daarna een begrensd weksignaal; annulering wordt ook eerst opgeslagen.
- SourceImportExecutor kiest uitsluitend het vastgelegde bronprofiel en de passende connector/processor. Afwijkende mappingversie of selectie wordt niet stilzwijgend vervangen.
- ImportAttemptRunner bewaakt de actuele claim, uitvoeringstijd, heartbeat, annulering en veilige afsluiting.
- De processors, assetmappers en geometriemappers geven CancellationToken door tot record-/pad-/coördinaatchecks.
- Resultaat, snapshotmetadata, definitieve tellingen, succes, audit en publicatie blijven één repositorytransactie.
- De bestaande Development-jobproef maakt/leest nu duurzame jobs. Het publieke GET /api/v1/jobs blijft nog fictief.

Er zijn geen nieuwe publieke mutatieroutes toegevoegd. De bestaande geheugenadapter blijft als eerdere model-/testcode bestaan; hij is niet meer de opslag van de Development-jobproef.

## Starten en controleren

Voer vanuit de reporoot uit:

~~~powershell
dotnet restore backend/NetUnify.Api.Tests/NetUnify.Api.Tests.csproj
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --storage-action=migrate
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --storage-action=check
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http
~~~

Migratie is expliciet. De worker weigert bij startup te starten met openstaande migraties; gewoon starten voert geen DDL uit. Development gebruikt data/netunify.db onder de reporoot, buiten Git en wwwroot. Buiten Development zijn expliciete provider en connectionstring nodig; zie de opslaghandleiding.

Laat de API draaien en voer in een tweede terminal uit:

~~~powershell
$job = Invoke-RestMethod -Method Post -Uri 'http://localhost:5216/dev/jobs/sample'
Invoke-RestMethod -Uri ('http://localhost:5216/dev/jobs/' + $job.jobId)
~~~

**Deze POST start een echte live Liander-import.** De response blijft 201 met Location en het geaccepteerde job-ID; hij wacht niet op verwerking. De GET-status kan inmiddels running, succeeded of failed zijn. Herhaal GET om de eindstatus te lezen. Status/tijden/tellingen worden uit SQLite gelezen en blijven na herstart behouden.

De zes Development-bronroutes blijven zelfstandige proeven en publiceren niet via de worker. Alle acht Development-routes ontbreken buiten Development. De publieke jobs-, cancel-, retry-, errors-, audit- en exportroutes volgen in features/b04-api-export-audit; de service/repository ondersteunen cancel/retry al.

## Grenzen en configuratie

| Instelling | Standaard |
| --- | --- |
| Worker:Enabled | true; false schakelt verwerking expliciet uit, niet de duurzame acceptatie |
| Worker:AttemptTimeoutSeconds | 120 seconden |
| Worker:SourceHttpTimeoutSeconds | 30 seconden per bron-HTTP-aanroep |
| Worker:HeartbeatSeconds | 20 seconden |
| Worker:CancellationPollSeconds | 1 seconde tijdens actieve uitvoering |
| Worker:RecoverySeconds | 30 seconden voor de lokale herstelronde |
| Worker:StedinShapefilePath | data/stedin/Middenspanningsverbindingen.shp onder reporoot |
| Storage:QueueCapacity / LeaseSeconds | 10 wachtend / lease 90 seconden |
| Actieve imports | één databasebrede sleuf |

Timing wordt gevalideerd, inclusief heartbeat kleiner dan een halve lease en pollinterval niet groter dan heartbeat. Een diagnoseconfiguratie met Worker:Enabled=false laat jobs wachten en is geen bewijs van een werkende import.

De bronselecties veranderen niet: Liander en Enexis ieder hun eigen vaste RD-bbox en maximaal 100 records; Stedin de eerste drie actieve fysieke records zonder bbox. Overmatige of afgekapt gemelde HTTP-antwoorden worden geen gedeeltelijk succesvolle import.

Het kanaal bevat hoogstens één samengevoegd signaal, geen jobs of requestdelegates. Startup en de lokale herstelronde lezen de database opnieuw. De sweep vangt ook een commit gevolgd door een verloren signaal en werk van een andere lokale host op. Dit is een bewuste aanpassing aan het eerdere ontwerp van uitsluitend wekken; kosten van periodiek lezen moeten bij een eventuele serverless migratie apart worden beoordeeld.

## Annulering, time-out en herstel

Browserdisconnect annuleert geen opgeslagen job. Een expliciet cancelverzoek blijft duurzaam staan; de monitor geeft het door aan de bronuitvoering. De runner wacht tot de uitvoering daadwerkelijk gestopt is voordat hij Cancelled vastlegt en de sleuf vrijgeeft. Een vóór publicatie opgeslagen cancelverzoek wint ook wanneer de bron net klaar is.

De time-outs zijn coöperatief en geen proceskill. Eigen HTTP-, hashing- en mappingcode gebruiken het token; een ononderbreekbare OS-/bibliotheekaanroep kan pas stoppen wanneer die aanroep terugkeert. De runner laat geen onbeheerde brontaak achter om ondertussen een tweede import te starten.

Time-out van de hele poging geeft JOB_TIMEOUT; een bron-HTTP-time-out geeft SOURCE_HTTP_ERROR. Host-stop wordt waar mogelijk WORKER_INTERRUPTED. Bij onbereikbare opslag of hard procesverlies blijft een onzekere lease staan en herstelt een volgende ronde die na expiratie. Een verloren of verlopen token publiceert niets. Een eerdere succesvolle snapshot blijft behouden.

Er is geen automatische volledige importretry. Een handmatige retry maakt een nieuwe poging met verwijzing naar de vorige. Veilige foutcodes worden opgeslagen; bronantwoorden, exceptionteksten en lokale paden niet.

## Stedin en kwaliteit

De uitvoerder opent alle vijf componenten privé met leesdeling voordat hij de bestaande vijfcomponentenhash berekent en de eerste actieve records leest. Op de lokale Windows-demo voorkomt dit schrijven/vervangen tijdens die combinatie. Handles worden ook bij fouten vrijgegeven. Ontbrekende componenten geven SOURCE_FILES_MISSING; een onleesbare/verkeerde bron geeft SOURCE_INVALID_RESPONSE. Bronbestanden blijven buiten Git.

De concrete sourceDataset bevat de ongewijzigde B03-hash. RetrievedAt wordt na ophalen/lezen vastgelegd; een onbekende bronpeildatum blijft null. Gemeten kwaliteitscounters: aanwezige geldige technische ID's, extra duplicaatvoorkomens en wegens duplicaat afgekeurde records. Geometrische bruikbaarheid voor alle bronrecords blijft null: bij duplicaten is die controle niet uitgevoerd, dus een afkeurcode wordt niet als meting verzonnen.

Stedin is in deze branch met fixtures getest. De echte vijf componenten zijn nog niet in data/stedin aanwezig op deze laptop; zonder plaatsing blijft het echte Stedin-profiel onbeschikbaar. De eerder gevonden lokale download is geen nieuwe live importcontrole.

## Uitgevoerd bewijs

- Drie echte connector-/processorcombinaties naar opgeslagen resultaten, met fixtures voor Liander, Enexis en Stedin; nulresultaat en duplicate quality.
- Veilige bronfouten, ontbrekende vijf Stedin-componenten, verkeerde encoding, bestandsslot, mapping-/selectiemismatch, recordlimiet en bron-HTTP-time-out.
- Jobtimeout, annulering vóór/tijdens bronwerk, wachten op een nog stoppende bron, host-stop, heartbeat, verloren lease en geen ongeldige/halve publicatie.
- Twee hosts tegen dezelfde SQLite-database verwerken dezelfde job slechts eenmaal.
- Startup zonder signaal, gemiste weksignalen, verlopen eigenaar, nieuwe retry-ID en idempotente herhaling.
- Een apart API-proces herstelt een eerder opgeslagen verlopen claim en toont WORKER_INTERRUPTED via de duurzame GET.
- Aparte API-processen bewijzen POST 201/Location, duurzame GET na procesherstart, onbekend 404 en jobroutes afwezig in Production. De HTTP-aanmaakcontrole zet de worker bewust uit om geen live bron aan te roepen.
- Definitieve build/test zonder compiler-/analyzerwaarschuwingen.

De .NET-basis voor hosted services en scopes staat in [Microsofts handleiding](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services?view=aspnetcore-10.0). De tests en repositorytransacties leveren het bewijs voor de NetUnify-specifieke garanties.

## Vervolg

features/b04-api-export-audit vervangt de fictieve publieke jobs, koppelt broncatalogus/cancel/retry en levert veilige errors/audit en exports. B04 als geheel blijft daarom open. Frontend, inzichten, lokale aanmelding, CI en een reproduceerbare lokale release volgen daarna; Azure blijft uitsluitend een optioneel plan.

**Geen KLIC en geen informatie voor graafveiligheid.**
