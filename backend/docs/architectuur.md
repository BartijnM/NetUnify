# Backendarchitectuur en infoschema

## Status — 10 december 2026

Dit is de technische bouwbasis voor afronding van NetUnify. Het model, de geheugenopslag, lokaal claimen/afronden en de LianderJobExecutor bestaan al. Duurzame EF Core/SQLite-opslag, worker en drie bronuitvoerders zijn nu gekoppeld. De echte jobs-API, catalogus, cancel/retry, errors/audit en exports zijn gekoppeld en beveiligd met rolpolicies/CSRF. De assets-/inzichten-API (B05) is gebouwd; lokale accounts/login en frontend volgen nog. Na B05 heeft de assistent 458 geslaagde tests uitgevoerd, 0 mislukt en 1 optionele live SQL Server-test overgeslagen. Zie [B04-opslag](b04-opslag.md), [B04-uitvoering](b04-uitvoering.md), [B04-API](b04-api-export-audit.md) en [B05](b05-inzichten.md) voor de gerealiseerde onderdelen; overige passages beschrijven het bouwdoel.

[Scope](../../docs/scope.md) · [API-contract](../../docs/api-contract.md) · [Afrondingsplan](../../docs/afrondingsplan.md) · [Bronfeiten](datasheet.md)

## Opslagkeuze

EF Core met SQLite is het doel voor de lokale demo. SQL Server/Azure SQL is optioneel voorbereid met een afzonderlijk migratiemodel. Beide providers delen een contracttest; de SQLite-uitvoering slaagt, de live SQL Server-test is overgeslagen zonder testserver. Offline model-/scriptcontrole bewijst geen live SQL Server-gedrag. Een SQL-targettest is alleen vereist bij een latere migratie.

Geometrie wordt als WKB met SRID 28992 opgeslagen, met minX/minY/maxX/maxY voor kandidaatselectie. NetTopologySuite doet de precieze geometrische selectie. Deze aanpak vermijdt een verschillende ruimtelijke providerimplementatie tijdens de kleine oplevering. Queries en aantallen blijven begrensd. Er wordt geen nationale of onbeperkte ruimtelijke schaalbaarheid geclaimd.

## Kernentiteiten

| Entiteit | Vereiste inhoud / regel |
| --- | --- |
| ImportJob | Guid, bronprofiel, operator, catalogusdataset, discipline, vastgelegde selectie, mappingVersion, status, actor-ID, UTC-tijden, cancelRequested, optionele tellingen, retryOf, veilige foutcode, lease en revisie |
| Asset | Nieuwe Guid per poging, jobId, sourceDataset, sourceRecordId, mappingVersion, elektriciteit/kabel, LV/MV, optionele kV en materiaal, RD-MultiLineString/WKB en envelope |
| QuarantineRecord | jobId, recordnummer, optionele sourceRecordId, reasonCode, veilige beperkte samenvatting |
| DatasetSnapshot | Guid, jobId, bronprofiel/selectie-identiteit, mappingVersion, concrete sourceDataset(s), ophaaltijd, bekende peildatum of null |
| PublishedDataset | Eén verwijzing naar de huidige snapshot per bronprofiel en vaste selectie |
| JobAuditEvent | Eigen ID, jobId, UTC-tijd, actor, gebeurtenis, vorige/nieuwe status, trace-ID; geen tokens, stacktrace of volledig bronrecord |
| WorkerSlot | Eén globale importsleuf, jobId, eigenaar, leaseUntil en revisie; ondersteunt het maximum van één actieve import |
| Idempotency | Actor + key, requesthash en resulterend job-ID; atomair met aanmaken of retry |

De catalogusdataset van Stedin is Stedin/Middenspanningsverbindingen. De concrete sourceDataset van assets bevat aanvullend de hash van de vijf broncomponenten. Die waarden mogen niet stilzwijgend als dezelfde identiteit worden behandeld.

Asset-ID's zijn niet stabiel over pogingen. De combinatie operator + concrete sourceDataset + sourceRecordId dient alleen voor herleidbaarheid binnen de vastgelegde bronversie. RetryOf verwijst naar de direct vorige poging; de vorige poging wordt nooit teruggezet naar Queued.

## Vaste bronprofielen

| Profiel | Selectie | Mapping |
| --- | --- | --- |
| liander-lv-sample | Laag 112; RD [210650,467800,210850,468000]; intersects, volledige lijnen | liander-lv-v1 |
| enexis-mv-sample | Provinciale laag 2; RD [252500,608250,252700,608450]; intersects, volledige lijnen | enexis-mv-v1 |
| stedin-mv-sample | Eerste drie actieve fysieke records, zonder bbox; vijf gekoppelde bestanden | stedin-mv-v1 |

ArcGIS-antwoorden zijn maximaal 100 records; afgekapt antwoord wordt een jobfout, geen onvolledige succesvolle import. De huidige importscope wordt niet uitgebreid met willekeurige bronbboxen of automatische landelijke paginering. De publieke kaartbbox is een apart leesfilter.

Voor Stedin worden verwijderde DBF-records overgeslagen, fysieke recordnummers behouden, PRJ/CPG gecontroleerd en de SHA-256-snapshot volgens B03 berekend. Bronbestanden blijven buiten Git. Geen automatische download of uitpakken door de huidige connector. De [B03-beschrijving](b03-drie-bronnen.md) blijft de bron voor exacte technische sleutels en hashes.

## Claims, grenzen en herstel

Startwaarden voor de applicatieconfiguratie:

| Instelling | Waarde |
| --- | ---: |
| Maximaal wachtende jobs, gedeeld over de database | 10 |
| Maximaal actieve imports, gedeeld over de database | 1 |
| Maximale uitvoeringstijd per poging | 120 seconden |
| HTTP-brontimeout | 30 seconden |
| Claimlease | 90 seconden |
| Heartbeat bij actieve uitvoering | iedere 20 seconden |
| Retry | handmatig; nieuwe poging, geen verborgen automatische herhaling |

Het gebouwde repositoryprotocol opent een serialiseerbare transactie en wijzigt eerst WorkerSlot.Revision om databasebreed schrijvers te serialiseren. Een uniek claimtoken en lease bewaken verdere wijzigingen. SQLite-concurrentietests controleren precies één winnaar via onafhankelijke verbindingen. UTC-ticks vermijden providerafhankelijke tijdsortering; de TimeProvider-klok wordt na wachten en vóór publicatie opnieuw gecontroleerd. Verlopen claims publiceren niets. Totale resultaat-WKB is standaard begrensd op 16 MiB.

De worker wordt gewekt na duurzaam aanmaken. Het begrensde lokale kanaal is geen takenopslag: een vol kanaal betekent dat al een weksignaal klaarstaat. De worker zoekt na een weksignaal alle uitvoerbare wachtende jobs in vaste volgorde op. Bij startup volgt eveneens een herstelronde. Voor de lokale SQLite-demo controleert een idle worker daarnaast iedere 30 seconden op gemiste weksignalen en verlopen leases. Dit vervangt het eerdere doel van uitsluitend signaleren: een commit gevolgd door een verloren signaal mag een job niet laten liggen. Een eventueel serverless cloudprofiel moet deze sweep en kosten apart beoordelen.

Een verlopen lease wordt als onderbroken poging Failed met foutcode WORKER_INTERRUPTED afgesloten. De vorige publicatie blijft staan. Alleen de actuele, niet-verlopen claim mag heartbeat, progress, afronding of publicatie schrijven. Een oud proces met een verlopen claim kan zijn resultaat niet alsnog publiceren. Herstel gebeurt bij opstart/wekken en, zolang actieve leases resteren, met een begrensde hersteltimer.

De levensduur van een browserrequest is niet de levensduur van een job. Browserdisconnect mag een opgeslagen opdracht niet annuleren. Host-stop, expliciete annulering en jobtimeout worden onderscheiden. Time-out levert Failed/JOB_TIMEOUT op; shutdown wordt waar mogelijk Failed/WORKER_INTERRUPTED, anders wordt de verlopen lease hersteld.

## Status, annulering en retry

- Aanmaken: Queued; nog geen start-/eindtijd en counts null.
- Claim: Queued naar Running met UTC-starttijd en claim.
- Succes: alleen de actuele claim kan Running naar Succeeded publiceren.
- Bronfout: Failed met veilige code; nooit als lege succesvolle selectie behandelen.
- Annuleren tijdens wachten: Cancelled zonder StartedAt.
- Annuleren tijdens uitvoering: eerst cancelRequested duurzaam vastleggen; pas na stoppen Cancelled.
- Een annuleringsverzoek dat vóór de succestransactie is geaccepteerd wint van succes. Zodra Succeeded is vastgelegd is annuleren te laat (409).
- Een herhaald annuleringsverzoek voor Cancelled is idempotent.
- Failed/Cancelled mogen een nieuwe Queued-retry krijgen. Dubbele aanvragen met dezelfde idempotencykey verwijzen naar dezelfde nieuwe poging.

De processors controleren annulering per bronrecord en kandidaat; geometriemapping controleert per pad/coördinaat. De runner bewaakt annulering standaard iedere seconde in de database en geeft een gekoppeld token door. Time-outs en stoppen zijn coöperatief: de runner wacht op het daadwerkelijk stoppen voordat de sleuf vrijkomt; hij laat geen onbeheerde brontaak achter.

## Resultaat en publicatie

Alle assets, quarantaine, kwaliteitscounters en snapshotmetadata worden bij de poging vastgelegd. In één succestransactie worden resultaat, definitieve tellingen, Succeeded, leasevrijgave, audit en de PublishedDataset-verwijzing geschreven. Ontbrekende jobverwijzingen, ongeldige aantallen, verkeerde mappingcontext of een verloren claim blokkeren publicatie.

Een mislukte of geannuleerde poging vervangt nooit de vorige gepubliceerde snapshot. In afgebroken pogingen kunnen voorlopige counters bestaan; die worden als voorlopig getoond en niet op een definitieve balans geforceerd.

De oude geheugenadapter en TryComplete blijven als eerdere model-/testcode bestaan. De Development-jobroutes gebruiken nu DurableJobService. De nieuwe duurzame repository bewaart resultaat en publicatie in één databasetransactie en retourneert onafhankelijke geometrieën en immutable metadata. Worker, publieke jobs-API, exports en de assets-/inzichten-API zijn gekoppeld.

## Geometrie en kwaliteit

Intern RD New, MultiLineString, volledige paden en puntvolgorde. GeoJSON gebruikt een aparte WGS84-kopie, longitude vóór latitude, zonder crs-member. De bestaande ProjNET-benadering en voorlopige tolerantie blijven expliciet: geen volledige RDNAPTRANS en slechts één onafhankelijk referentiepunt gecontroleerd.

Kwaliteitscounters worden gemeten bij bronvalidatie en opgeslagen. Meet ID-volledigheid, extra dubbele ID-voorkomens, aantal wegens duplicaat afgekeurde records, geometrische bruikbaarheid en bekende spanning/materiaal afzonderlijk. Afkeurprioriteit blijft ongewijzigd: alle dubbele technische ID's worden afgekeurd vóór de uiteindelijke geometriemapping. Een niet-uitgevoerde geometriecontrole mag niet als een gemeten fout of succes worden afgeleid uit alleen de quarantainecode.

Onbekende of niet gemeten waarden worden null met een verklaring; noemer nul geeft null. Dichtheid gebruikt alleen de lengte van een RD-geometriekopie binnen het expliciete analysegebied, gedeeld door de oppervlakte in km². Bewaarde geometrie en exports blijven volledig. Zonder geldig gebied is dichtheid null; Stedin heeft standaard geen bbox. De drie bronselecties worden niet als vergelijkbare volledige netten gerangschikt. Gebouwd in B05: met een kaartbbox is het analysegebied de doorsnede met de vaste bronselectie; een gezamenlijke dichtheid bestaat alleen bij één gekozen snapshot. De WGS84-bbox wordt met de omgekeerde ProjNET-benadering naar RD omgezet (gemeten rondreis circa 1,2 cm).

## Security en observatie

Het lokale beveiligingsdoel gebruikt accounts met gehashte wachtwoorden, HttpOnly-authcookies, beperkte sessieduur en CSRF-controle op mutaties. Lezen vereist Analyst of Admin; muteren vereist Admin. De server bepaalt de rol. Geen hardcoded demowachtwoorden of willekeurige roleheaders. Een Development-testidentity is geen werkende lokale aanmelding en mag buiten Development geen toegang geven. Cookie-authenticatie, rolpolicies en CSRF voor de jobs-API zijn nu aangesloten en met testidentiteiten gecontroleerd. De beveiligingsbranch bouwt nog de eigen lokale accounts en login/logout; er is nog geen echte gebruikersaanmelding.

Logging gebruikt trace-ID, job-ID en veilige foutcode. De repository legt audit transactioneel vast; HTTP-auditweergave volgt nog. Configuratie en lokale auth-/cursor-sleutels blijven privé en buiten Git. Entra, managed identity en Key Vault horen uitsluitend bij het [optionele Azure-plan](../../docs/azure-deployment.md).

Externe docent-review blijft open. De lokale demo publiceert geen dataset op internet; voorwaarden voor eventuele externe herpublicatie blijven zichtbaar. Azure-eligibility is geen lokale acceptatie-eis.
