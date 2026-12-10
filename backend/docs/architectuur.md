# Backendarchitectuur en infoschema

## Status — 10 december 2026

Dit is de technische bouwbasis voor afronding van NetUnify. Het model, de geheugenopslag, lokaal claimen/afronden en de LianderJobExecutor bestaan al. Duurzame opslag, een gekoppelde worker, publieke doel-API, beveiliging en frontend zijn vervolgimplementatie. De assistent heeft 231 tests uitgevoerd: 0 mislukt en 0 overgeslagen.

[Scope](../../docs/scope.md) · [API-contract](../../docs/api-contract.md) · [Afrondingsplan](../../docs/afrondingsplan.md) · [Bronfeiten](datasheet.md)

## Opslagkeuze

EF Core met SQL Server/Azure SQL is het deploymentdoel. Een SQLite-provider ondersteunt lokaal ontwikkelen en repositorytests zonder verplichte Docker- of SQL Server-installatie. Providergebonden migraties worden gescheiden gehouden en beide providers krijgen dezelfde contracttests. SQLite-tests gelden niet als bewijs dat SQL Server-transacties of migraties werken; dat wordt vóór cloudoplevering afzonderlijk getest.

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

Het repositoryprotocol voert claim en WorkerSlot-wijziging in één transactie uit, met een gecontroleerde revisie en uniek claimtoken. Providergebonden serialisatie/CAS moet in integratietests precies één winnaar opleveren. Een lokale lock alleen is onvoldoende.

De worker wordt gewekt na duurzaam aanmaken. Het begrensde lokale kanaal is geen takenopslag: een vol kanaal betekent dat al een weksignaal klaarstaat. De worker zoekt na een weksignaal alle uitvoerbare wachtende jobs in vaste volgorde op. Bij startup volgt eveneens een herstelronde. Idle workers pollen de database niet voortdurend, zodat een gratis serverless database kan pauzeren.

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

Tijdens synchroon mappen moet de vervolgimplementatie tussentijdse cancellationchecks toevoegen. De huidige Liander-uitvoerder heeft alleen checks rond de processor. Dat is een bestaande beperking, geen reeds gerealiseerde snelle annulering.

## Resultaat en publicatie

Alle assets, quarantaine, kwaliteitscounters en snapshotmetadata worden bij de poging vastgelegd. In één succestransactie worden resultaat, definitieve tellingen, Succeeded, leasevrijgave, audit en de PublishedDataset-verwijzing geschreven. Ontbrekende jobverwijzingen, ongeldige aantallen, verkeerde mappingcontext of een verloren claim blokkeren publicatie.

Een mislukte of geannuleerde poging vervangt nooit de vorige gepubliceerde snapshot. In afgebroken pogingen kunnen voorlopige counters bestaan; die worden als voorlopig getoond en niet op een definitieve balans geforceerd.

De huidige TryComplete bewaart resultaat en status alleen binnen één geheugeninstantie. Het retourneert bestaande objectreferenties en is geen onveranderlijke snapshot, database-transactie of cloudpublicatie. De duurzame repository moet kopieën/DTO's teruggeven en objectmutatie buiten het repositoryprotocol voorkomen.

## Geometrie en kwaliteit

Intern RD New, MultiLineString, volledige paden en puntvolgorde. GeoJSON gebruikt een aparte WGS84-kopie, longitude vóór latitude, zonder crs-member. De bestaande ProjNET-benadering en voorlopige tolerantie blijven expliciet: geen volledige RDNAPTRANS en slechts één onafhankelijk referentiepunt gecontroleerd.

Kwaliteitscounters worden gemeten bij bronvalidatie en opgeslagen. Meet ID-volledigheid, extra dubbele ID-voorkomens, aantal wegens duplicaat afgekeurde records, geometrische bruikbaarheid en bekende spanning/materiaal afzonderlijk. Afkeurprioriteit blijft ongewijzigd: alle dubbele technische ID's worden afgekeurd vóór de uiteindelijke geometriemapping. Een niet-uitgevoerde geometriecontrole mag niet als een gemeten fout of succes worden afgeleid uit alleen de quarantainecode.

Onbekende of niet gemeten waarden worden null met een verklaring; noemer nul geeft null. Dichtheid gebruikt alleen de lengte van een RD-geometriekopie binnen het expliciete analysegebied, gedeeld door de oppervlakte in km². Bewaarde geometrie en exports blijven volledig. Zonder geldig gebied is dichtheid null; Stedin heeft standaard geen bbox. De drie bronselecties worden niet als vergelijkbare volledige netten gerangschikt.

## Security en observatie

De API valideert Entra-tokenissuer, audience, scopes en rollen. Lezen vereist Analyst of Admin; muteren vereist Admin. Autorisatie gebeurt server-side. Development-auth mag alleen in een expliciet lokaal profiel en is buiten Development niet activeerbaar. Productie zonder geldige identityconfiguratie start niet met anonieme imports.

Logging gebruikt trace-ID, job-ID en veilige foutcode. Audit wordt transactioneel vastgelegd. User secrets zijn lokaal; cloud gebruikt managed identity voor SQL/opslag en Key Vault waar geheimen nodig zijn. Deployment en keys/rollen worden pas na account- en kostcontrole ingericht.

Externe docent-review, Azure-eligibility en vrijgave van bronherpublicatie blijven afzonderlijke oplevercontroles.
