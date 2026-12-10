# B04 — Duurzame lokale opslag

## Status — 10 december 2026

Dit document bewaart het bewijs van de opslagbranch (305 geslaagde tests). De latere [uitvoeringsbranch](b04-uitvoering.md) koppelt inmiddels de worker en Development-jobroutes; de onderstaande vermeldingen van nog niet gekoppelde routes beschrijven het eerdere opslagmeetmoment.

Deze branch implementeert de databasebasis voor de **lokale demo**. De ontwikkelaar heeft tijdens deze stap aangegeven dat een Azure-deployment niet nodig is; een document met de toekomstige Azure-opzet volstaat.

De assistent heeft de volledige suite uitgevoerd: **305 geslaagd, 0 mislukt, 1 overgeslagen (306 totaal)**. De overgeslagen test is de optionele live SQL Server-providercontracttest: er is geen aparte testserver geconfigureerd. De twee migratiemodellen en het SQL Server-idempotente migratiescript zijn wel zonder verbinding gecontroleerd. Dit bewijst geen live SQL Server-gedrag.

## Wat is gebouwd?

- EF Core 10.0.11, SQLite voor lokale opslag en optionele SQL Server-provider.
- Gescheiden SQLite-/SQL Server-contexten en initiële migraties, met een gepinde lokale dotnet-ef-tool.
- Jobs, idempotencykeys, één globale workersleuf, snapshots, gepubliceerde verwijzingen, assets, quarantaine en audit.
- IDurableImportJobRepository met aanmaken, retry, claimen, heartbeat, progress, annulering, falen, herstel, afronden en lezen.
- UTC-ticks voor opgeslagen tijden, zodat beide providers dezelfde ordening en leasevergelijking kunnen gebruiken.
- RD-WKB, SRID en envelope; resultaten worden bij lezen opnieuw opgebouwd. Aanpassing aan een geretourneerde geometrie wijzigt de database niet.
- Configuratie en twee beheeracties: migreren en controleren.

De bestaande ImportJobService en Development-routes gebruiken voorlopig nog de geheugenadapter. De duurzame repository is geregistreerd, maar wordt pas in de uitvoerings-/API-branches op de echte jobketen aangesloten. Een oude Development-job die Queued blijft is daarom geen defect van deze opslagbranch.

## Lokale database aanmaken en controleren

Voer vanuit de reporoot uit:

~~~powershell
dotnet tool restore
dotnet restore backend/NetUnify.Api.Tests/NetUnify.Api.Tests.csproj
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --storage-action=migrate
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --storage-action=check
~~~

De http-launchprofile activeert Development en de SQLite-provider. Zonder expliciete connectionstring staat de database in data/netunify.db onder de reporoot. De hele data-map is uitgesloten van Git. SQLite gebruikt foreign keys; de busy-timeout is 30 seconden.

De beheeractie migreert of controleert en sluit daarna het proces af; er wordt geen HTTP-server gestart. Check rapporteert provider, aantallen jobs/publicaties en nul openstaande migraties. De applicatie voert bij normale startup niet automatisch database-DDL uit.

Buiten Development is een expliciete Storage:ConnectionString nodig. Configureer dan tevens expliciet Storage:Provider als Sqlite voor een lokale gepubliceerde demo of SqlServer voor de optionele targetprovider. Gebruik geen connectionstring met geheimen in Git. Het latere lokale demostartscript levert deze configuratie aan.

Gebruik voor databasebeheer deze runtimecommando's. De design-time factories zijn bedoeld voor migraties genereren; de SQLite-designfactory gebruikt standaard geheugen en is geen verwijzing naar de normale demodatabase.

## Configuratie

| Instelling | Startwaarde / betekenis |
| --- | --- |
| Storage:Provider | Sqlite in het lokale Development-profiel; SqlServer alleen expliciet configureren |
| Storage:ConnectionString | Buiten Development verplicht; lokaal standaard data/netunify.db |
| Storage:QueueCapacity | 10 wachtende jobs, toegestane configuratie 1–100 |
| Storage:LeaseSeconds | 90 seconden, toegestane configuratie 30–300 |
| Storage:MaxResultGeometryBytes | 16 MiB per resultaat; bewaakt totale WKB-opslag |

De workersleuf begrenst actieve imports databasebreed op één. Limieten op uitvoeringstijd/bron-HTTP horen bij de volgende uitvoeringsbranch; de repository voert zelf geen bronaanroepen uit.

## Schrijfprotocol en herstel

Alle schrijvers openen een serialiseerbare transactie en wijzigen eerst de revisie van de vaste WorkerSlot-rij. Zo serialiseert de **database** de beoordeling van wachtrij, claims, idempotentie en publicatie. Er is geen statische proceslock als fundament. Daarna worden de actuele toestand en het claimtoken gecontroleerd.

Een claim bevat een uniek token en eigenaar. Heartbeat kan de lease verlengen maar niet verkorten. Een oud tijdstip van de aanroeper kan een inmiddels verstreken lease niet geldig maken: na het wachten wordt de actuele TimeProvider-klok gebruikt. Vóór publicatie is er opnieuw een leasecontrole. Verlies van de lease tijdens voorbereiden van publicatie rolt de transactie terug.

Een verlopen lease wordt Failed/WORKER_INTERRUPTED; de volgende claim kan de vrijgekomen sleuf gebruiken. Het oude token kan geen progress, heartbeat, falen, annulering of resultaat meer schrijven. SQL Server execution-strategy-retries gebruiken nieuwe contexten/transacties; een claimtoken blijft binnen één aanroep gelijk.

Idempotencykeys zijn actor- en aanvraaggebonden. Dezelfde actor/key en inhoud geven dezelfde job terug, ook als de queue inmiddels vol is. Andere inhoud geeft IDEMPOTENCY_CONFLICT. Vergelijking is expliciet hoofdlettergevoelig, ook in het SQL Server-schema. Retry is een nieuwe poging met verwijzing naar de direct vorige; er is geen verborgen automatische herhaling.

## Resultaat en publicatie

Afronden vereist de actuele Running-claim, juiste mappingversie en concrete broncontext, sluitende tellingen, passende job-ID's, bruikbare RD-lijnen en passende bronrecordlimieten. Stedin vereist de concrete datasetverwijzing met lowercase vijfcomponenten-SHA-256.

Assets, quarantaine, metadata, definitieve tellingen, Succeeded, leasevrijgave, audit en de huidige publicatieverwijzing worden in één transactie opgeslagen. Validatie- of databasefouten laten geen halve snapshot of gewijzigde publicatie achter. De vorige snapshot blijft bij mislukking en annulering beschikbaar.

Herhaald afronden met hetzelfde reeds geslaagde claimtoken geeft AlreadyCompleted; het eerder opgeslagen resultaat wordt niet vervangen en er komt geen tweede publicatie-event. Een verloren claim geeft ClaimLost.

Annulering tijdens Running is eerst een duurzaam verzoek. Alleen de worker bevestigt dat de verwerking is gestopt. Een vóór publicatie geaccepteerd verzoek wint van succes. Zodra Succeeded is vastgelegd geeft annuleren CANCEL_TOO_LATE. Quarantaine hoort bij een afgerond resultaat; een afgebroken poging kan voorlopige counters hebben zonder definitieve balans.

## Uitgevoerde controles

- De oorspronkelijke 231 tests blijven slagen.
- 74 nieuwe geslaagde controles: echte SQLite-migraties, drie bronprofielen, geometry-roundtrip, herhaalde migratie, queue/idempotency-races, claims en leases, retry/cancel, progress, ongeldige invoer, metadata en geometriegrenzen.
- Rollback bij een echte databaseconstraintfout behoudt status, historie, publicatieverwijzing en audit.
- Parallel afronden bewaart precies één resultaat; verlopen tokens en mid-publicatie-expiratie publiceren niets.
- Een nieuw applicatieproces leest eerder gecommitteerde jobs en publicaties terug.
- Afzonderlijke migratie-/checkprocessen slagen met nul openstaande migraties.
- HTTP-smoke: bestaande fictieve jobs blijven leesbaar; Development-POST 201, ophalen 200 en onbekend ID 404. Beide jobproefroutes geven in Production 404.
- Build zonder compiler-/analyzerwaarschuwingen. NuGet-audit meldt geen bekende kwetsbare pakketten in de huidige projectafhankelijkheden.

Een meegekomen kwetsbare Pkcs-afhankelijkheid is expliciet opgehoogd naar 10.0.13; zie [Microsoft-advisory](https://github.com/advisories/GHSA-846f-f764-76mx). Dit is een pakketcontrole, geen garantie dat iedere denkbare kwetsbaarheid uitgesloten is.

## Optionele SQL Server-controle

Dezelfde providercontracttest staat klaar voor SQL Server. Stel NETUNIFY_SQLSERVER_TEST_CONNECTION alleen in op een eigen, aparte database waarvan de naam begint met NetUnifyTests_. De test migreert en schrijft daar testdata; gebruik geen bedrijfs- of demodatabase. Er wordt niet automatisch een server geïnstalleerd of testdatabase verwijderd.

~~~powershell
dotnet test backend/NetUnify.Api.Tests/NetUnify.Api.Tests.csproj --filter FullyQualifiedName~SqlServerRunsTheSameProviderContract
~~~

Zonder die configuratie is de test expliciet overgeslagen, nooit stilzwijgend geslaagd. Live SQL Server/Azure-controle is geen vereiste voor de lokale demo en blijft voor een eventuele cloudmigratie open.

## Vervolg

features/b04-uitvoering verbindt claimen, uitvoerders voor drie bronnen, annulering en resultaatopslag met een begrensde worker. Daarna volgen de echte API, inzichten, frontend, lokale gebruikersrollen, CI en lokale demo-instructies. Azure wordt uitsluitend als optioneel migratieplan beschreven.
