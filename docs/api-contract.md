# API-contract v1 — bouwbasis

## Status — 10 december 2026

Dit document was de bouwbasis voor backend en frontend en beschrijft nu het **gebouwde** contract; afwijkingen en strengere invullingen staan bij het betreffende onderdeel. Het is geen OpenAPI-uitvoer (die bestaat alleen in Development). Een praktische inleiding met een PowerShell-voorbeeld staat in de [handleiding](handleiding.md#api). De technische keuzes vervangen de open voorstellen uit de eerdere conceptversie; een externe docent-review is hiermee niet automatisch afgerond.

**Gebouwd:** duurzame jobs-/bronnencatalogus-API, detail, cancel/retry, errors/audit, GeoJSON-/CSV-exports, health, CSRF-bootstrap en (B05) GET /assets en GET /insights. GET /api/v1/jobs geeft echte gegevens. De acht Development-proefroutes blijven afzonderlijk lokaal beschikbaar. Na B05 voerde de assistent de volledige suite uit: 458 geslaagd, 0 mislukt en 1 optionele live SQL Server-test overgeslagen. Zie [B05](../backend/docs/b05-inzichten.md).

Cookie-authenticatie, Analyst/Admin-policies en CSRF zijn aangesloten. **Sinds I01 zijn lokale accounts en login/me/logout gebouwd**; zonder geldige sessie geeft de app 401. Na I01 voerde de assistent de volledige suite uit: 489 geslaagd, 0 mislukt, 1 overgeslagen. Tests registreren uitsluitend binnen de testhost een identiteit; de app zelf accepteert die niet.

**Sinds b01-integratie** serveert de API ook de gebouwde frontend vanaf dezelfde origin. Dat verandert het contract niet: onder /api en /health blijven onbekende routes 404 als Problem Details en krijgen nooit index.html. Iedere response draagt beveiligingskoppen en een CSP (zie [backend/README](../backend/README.md#frontend-op-dezelfde-origin)). De frontend is met browsertests tegen deze echte API gecontroleerd; na b01 voerde de assistent de volledige suite uit: 508 geslaagd, 0 mislukt, 1 overgeslagen.

## Algemene regels

- Basisroute /api/v1; JSON gebruikt camelCase. ID's zijn GUID-strings; tijdstempels ISO 8601 in UTC.
- Data lezen vereist Analyst of Admin; data muteren vereist Admin. Niet aangemeld: 401; onvoldoende rechten: 403. Authbootstrap en health zijn de hieronder benoemde uitzonderingen.
- Intern RD New; GeoJSON EPSG:4326, [longitude, latitude], MultiLineString en application/geo+json, zonder crs-member.
- Onbekend blijft null; nooit gokken of ontbrekende spanning/materiaal als nul interpreteren.
- GET op een onbekende ID geeft 404. Ongeldige invoer geeft 400, verboden toestand 409, volle wachtrij 429 met Retry-After.
- Fouten gebruiken application/problem+json met type, title, status, detail, instance, code en traceId. Geen stacktrace, lokaal pad, token of ongefilterd bronantwoord.
- Development-routes ontbreken buiten Development. Productie zonder identityconfiguratie start niet met anonieme mutaties.

## Aanmelding voor de lokale demo — gebouwd (I01)

Lokale accounts gebruiken gehashte wachtwoorden (ASP.NET Core Identity PasswordHasher) en een HttpOnly-authcookie NetUnify.Session op dezelfde origin: SameSite=Strict, Secure buiten Development, 30 minuten absolute duur zonder verlenging. De backend bepaalt Analyst/Admin en controleert per aanvraag of het account actief is en beveiligingsstempel en rol nog kloppen. Mutaties gebruiken een antiforgerytoken in X-CSRF-TOKEN; uitsluitend een cookie of Idempotency-Key is daarvoor onvoldoende. De browser ontvangt geen herbruikbaar authgeheim in localStorage. Accounts worden alleen via de beheeropdracht --account-action aangemaakt (zie [backend/README](../backend/README.md#lokale-accounts)).

- GET /auth/csrf: anoniem beschikbaar voor bootstrap; geeft {"token": "…"} en een antiforgerycookie uit.
- POST /auth/login: anoniem bereikbaar maar CSRF-beveiligd; body {"userName", "password"} (max. 64/128 tekens). 200 met {"userName", "role"} en de sessiecookie. Onbekend, onjuist, uitgeschakeld of geblokkeerd: steeds 401 INVALID_CREDENTIALS. Na 5 mislukte pogingen 15 minuten blokkade per account; meer dan 10 verzoeken per minuut per IP: 429 TOO_MANY_ATTEMPTS met Retry-After. Ongeldige body: 400 INVALID_REQUEST. Geen hardcoded account.
- GET /auth/me: {"userName", "role"} of 401.
- POST /auth/logout: aangemeld (ook Analyst) en CSRF-beveiligd; 204. Beëindigt alle sessies van het account, ook gekopieerde cookies.

Na een identitywissel wordt een passend nieuw CSRF-token opgehaald. Onjuist of ontbrekend token geeft 400 met veilige foutcode. Geen willekeurige roleheader als aanmelding. Entra is uitsluitend een optioneel toekomstig migratieontwerp.

## Broncatalogus en importinvoer

GET /sources retourneert items met sourceProfile, operator, dataset, discipline, mappingVersion, selection, available, unavailableReason en bronvermelding. De server bepaalt de broncontext:

| sourceProfile | operator / catalogusdataset | selection |
| --- | --- | --- |
| liander-lv-sample | Liander / Liander_Open_Data_Elektra/112 | RD-bbox [210650,467800,210850,468000] |
| enexis-mv-sample | Enexis / ProvincieGroningen/EnergieEnexis/2 | RD-bbox [252500,608250,252700,608450] |
| stedin-mv-sample | Stedin / Stedin/Middenspanningsverbindingen | firstActiveRecords, limit 3, bbox null |
| liander-lv-gebied | Liander / Liander_Open_Data_Elektra/112 | area: gekozen gebied, max. 25 km² en 5000 lijnen |
| enexis-mv-gebied | Enexis / ProvincieGroningen/EnergieEnexis/2 | area: gekozen gebied, max. 25 km² en 5000 lijnen |
| stedin-mv-gebied | Stedin / Stedin/Middenspanningsverbindingen | area: gekozen gebied, max. 25 km² en 5000 lijnen |

selection beschrijft het CRS en de vaste selectie; preservesFullGeometry is daarnaast true. Sinds B06 hebben items ook areaSelection (true bij een gebiedsprofiel) en areaLimits ({"maxAreaKm2": 25, "maxRecords": 5000}, null bij een vast profiel). Een gebiedsprofiel heeft in de catalogus het sjabloon {"kind": "area", "crs": "EPSG:28992", "maxAreaKm2": 25, "maxRecords": 5000}; de job krijgt de concrete selectie. De concrete Stedin-sourceDataset wordt na lezen met de vijfcomponentenhash vastgelegd. Ontbrekende bestanden zetten available op false met SOURCE_FILES_MISSING; de catalogus als geheel blijft leesbaar.

POST /jobs ontvangt:

~~~json
{
  "sourceProfile": "liander-lv-sample",
  "mappingVersion": "liander-lv-v1"
}
~~~

sourceProfile is verplicht. mappingVersion is optioneel als controle tegen een verouderde catalogus; een niet-ondersteunde versie geeft 409/MAPPING_VERSION_UNSUPPORTED. De server bewaart zijn volledige gekozen broncontext bij de job. Onbekende invoervelden worden afgekeurd. Het eerdere concept met vrij aangeleverde operator/dataset/discipline/bbox wordt hiermee vervangen: er zijn nog geen clients van dat POST-contract gebouwd en de vaste profielscope voorkomt een onbedoelde landelijke import.

Gebiedsimport (B06, gebouwd): een gebiedsprofiel vereist daarnaast bbox, een WGS84-kader [west, zuid, oost, noord]:

~~~json
{
  "sourceProfile": "liander-lv-gebied",
  "mappingVersion": "liander-lv-v1",
  "bbox": [5.89, 51.975, 5.919, 51.993]
}
~~~

De vier waarden zijn eindig, west < oost en zuid < noord, longitude tussen 3 en 8 en latitude tussen 50 en 54; anders 400/INVALID_BBOX. De server zet het kader om naar het omsluitende RD-kader (EPSG:28992, naar buiten afgerond op hele meters). Dat kader is de opgeslagen selectie ({"kind": "bbox", "crs": "EPSG:28992", "bbox": [...]}) en de invoer voor de idempotentiehash; het hashalgoritme is ongewijzigd. Groter dan 25 km² geeft 400/AREA_TOO_LARGE. Een gebiedsprofiel zonder bbox geeft 400/AREA_REQUIRED, een vast profiel met bbox 400/AREA_NOT_ALLOWED. Retry hergebruikt het opgeslagen gebied.

Uitvoering: Liander en Enexis tellen eerst met returnCountOnly. Meer dan 5000 lijnen geeft direct een mislukte job met SELECTION_TOO_LARGE, zonder features op te halen. Daarna volgen pagina's van 1000 op OBJECTID-volgorde (resultOffset), elk met een eigen time-out van 30 seconden. Komen er toch meer dan 5000 binnen, dan mislukt de job ook met SELECTION_TOO_LARGE. Stedin leest het lokale bestand sequentieel en selecteert lijnen die het kader raken, met hun echte recordnummer als bron-ID. Er wordt niets gepubliceerd bij een weigering. Per profiel is er één huidige publicatie: een nieuw gebied vervangt het vorige gebied van dat profiel, niet de sample.

## Routes en uitkomsten

| Methode en route | Antwoord / regel |
| --- | --- |
| GET /sources | 200 met catalogus en beschikbaarheid |
| POST /jobs | 202 JobDetailDto, Location naar /api/v1/jobs/{id}; alleen na duurzame acceptatie |
| GET /jobs | 200 met items en nextCursor |
| GET /jobs/{id} | 200 JobDetailDto of 404 |
| POST /jobs/{id}/retry | 202 JobDetailDto van een nieuwe poging met nieuwe ID, Location en RetryOf; alleen Failed/Cancelled |
| POST /jobs/{id}/cancel | 202 met actuele jobId, status en cancelRequested; toestandregels hieronder |
| GET /jobs/{id}/errors | 200 met gepagineerde veilige quarantaine |
| GET /jobs/{id}/audit | 200 met gepagineerde auditgebeurtenissen |
| GET /jobs/{id}/exports/assets | 200 GeoJSON voor een Succeeded-poging; anders 409/RESULT_NOT_AVAILABLE |
| GET /jobs/{id}/exports/errors | 200 UTF-8 CSV voor een afgesloten poging; nul fouten geeft alleen de header |
| GET /assets | 200 begrensde GeoJSON FeatureCollection van gekozen gepubliceerde snapshots |
| GET /insights | 200 kwaliteits-, mix- en gebiedsgebonden uitkomsten |
| GET /health/live | Liveness zonder bron- of databaseaanroep |
| GET /health/ready | Readiness met begrensde databasecontrole, geen interne details |

Health-routes vallen buiten /api/v1 en geven 200 of 503. Freemium-hosting krijgt geen frequente database-readinessprobe die onbedoeld de database wakker houdt.

De assetexport bevat volledige geaccepteerde lijnen van die poging, ook wanneer een kaartbbox kleiner is. CSV bevat jobId, recordNumber, sourceRecordId en reasonCode; velden worden gequote en tekst die een spreadsheetformule kan starten wordt veilig geëxporteerd. Content-Disposition gebruikt een servergegenereerde bestandsnaam. Quarantaine, audit en exports blijven geautoriseerd; een URL met GUID is geen toegangscontrole.

## Idempotentie en grenzen

POST /jobs en POST /jobs/{id}/retry vereisen Idempotency-Key: 1–128 zichtbare ASCII-tekens. De UI genereert één UUID per bedoelde aanvraag en hergebruikt die bij netwerkherhaling. Actor, route/doel en genormaliseerde requesthash horen bij de key.

Dezelfde actor/key en dezelfde aanvraag geven hetzelfde job-ID en 202 terug; er ontstaat geen tweede poging, ook niet bij gelijktijdige aanvragen of een inmiddels volle wachtrij. Dezelfde actor/key met andere inhoud geeft 409/IDEMPOTENCY_CONFLICT. Een andere key is een andere bedoelde aanvraag. Keys blijven aan de bewaarde jobs gekoppeld.

Maximaal 10 Queued-jobs en 1 actieve import worden databasebreed afgedwongen. Een nieuwe, niet-idempotent herhaalde aanvraag bij volle queue geeft 429/QUEUE_FULL met Retry-After: 10. De uitvoeringstijd is maximaal 120 seconden, met 30 seconden per bron-HTTP-aanroep. Queuecapaciteit, één actieve claim, worker-time-out en bron-HTTP-time-out zijn geïmplementeerd. De jobs-API vertaalt een volle queue naar HTTP 429 met Retry-After: 10. De time-outs werken via coöperatieve annulering; de sleuf komt vrij wanneer de bronuitvoering werkelijk gestopt is.

## Jobmodellen

JobDto behoudt de bestaande velden:

~~~json
{
  "jobId": "00000000-0000-0000-0000-000000000001",
  "operator": "Liander",
  "dataset": "Liander_Open_Data_Elektra/112",
  "status": "queued",
  "submittedAt": "2026-12-10T10:00:00+00:00",
  "counts": null
}
~~~

JobDetailDto voegt sourceProfile, discipline, selection, mappingVersion, startedAt, finishedAt, retryOf, cancelRequested, countsAreFinal, errorCode en resultAvailable toe. Alleen na opgeslagen succesvolle afronding is resultAvailable true. Lease- en infrastructuurgegevens worden niet publiek geretourneerd.

counts bestaat uit read, accepted en quarantined, niet-negatieve long-getallen. Bij volledig resultaat geldt read = accepted + quarantined. Een lege succesvolle import heeft 0/0/0, countsAreFinal true en een lege beschikbare FeatureCollection. Bij Queued zijn counts null. Bij Running/Failed/Cancelled kunnen voorlopige tellingen of null bestaan, met countsAreFinal false.

Statusstrings: queued, running, succeeded, failed, cancelled. De huidige enum hoeft niet als getal naar clients te worden geserialiseerd.

## Annulering, retry en herstel

Bij Queued kan annulering direct Cancelled vastleggen, met StartedAt null. Bij Running wordt cancelRequested duurzaam opgeslagen en wordt een weksignaal gegeven. De status blijft running tot de verwerking werkelijk is gestopt. Een herhaald verzoek voor Cancelled blijft 202; Succeeded of Failed geeft 409/CANCEL_TOO_LATE.

Als annulering is geaccepteerd vóór de succestransactie mag die poging geen nieuwe datasetversie publiceren. Zodra succes is vastgelegd is annulering te laat. De databasebeslissing is leidend, niet een status die de browser eerder las.

Retry kopieert het bronprofiel, de selectie en de vastgelegde mappingversie naar een nieuwe poging. RetryOf verwijst naar de direct vorige poging. Het is een nieuwe bronaanroep: live brondata kan veranderd zijn. Bitidentieke herhaling is alleen mogelijk wanneer dezelfde onveranderlijke bronbestanden/snapshot werkelijk beschikbaar zijn; zij wordt niet zonder bewijs beloofd. Een vorige publicatie blijft beschikbaar bij falen of annulering.

Een verlopen workerlease geeft WORKER_INTERRUPTED; time-out geeft JOB_TIMEOUT. Beide eindigen als Failed en kunnen met een nieuwe poging worden herhaald. Er is geen verborgen automatische retry van een volledige import.

## Paginering, filters en snapshots

Jobs, errors en audit gebruiken items/nextCursor. limit is standaard 50, maximaal 200; ongeldig bereik geeft 400. Jobs sorteren submittedAt aflopend en jobId oplopend. Jobsfilters: operator en status, met gevalideerde waarden. Errors sorteren op recordNumber en daarna event-ID; audit op UTC-tijd en daarna event-ID. GUID-tiebreakers gebruiken de lowercase canonieke tekst met binaire databasecollation. Jobs, errors en audit gebruiken keysetpaginering en zijn live lijsten: statussen of nieuwe auditgebeurtenissen kunnen tijdens bladeren veranderen; zij claimen geen historische momentopname.

GET /assets gebruikt limit standaard 100, maximaal 1000 (sinds B06; was 200), en filters operator, voltageClass, material, optioneel bbox en optioneel een Succeeded-jobId voor een historische poging. Zonder jobId worden bij het eerste verzoek de gepubliceerde snapshots van de gekozen bronprofielen vastgelegd. De server retourneert die snapshot-ID's in metadata; iedere volgende pagina blijft aan dezelfde versievector gebonden, ook als ondertussen een nieuwe import slaagt. Alle filters en de sorteersleutel zijn aan de cursor gebonden.

Gebouwde invulling (B05): operator en voltageClass zijn profielkenmerken en beperken de snapshotkeuze; material is een exacte, hoofdlettergevoelige waarde. Een onbekende jobId geeft 404/JOB_NOT_FOUND, een niet-geslaagde 409/RESULT_NOT_AVAILABLE. Sortering op lowercase asset-GUID met binaire collation. metadata bevat crs, geometry=full, bboxMode, limit, returned, nextCursor, filters en snapshots (met current-vlag).

Een cursor is opaque, beschermd tegen wijziging, maximaal 30 minuten geldig en gebonden aan de filters en snapshot(s). Gewijzigde filters, een verlopen of ongeldige cursor geven 400/INVALID_CURSOR. De bescherming gebruikt persistent geconfigureerde sleutels; sleutels komen niet in de browser. Voor jobs/errors/audit gebruikt de API nu ASP.NET Core Data Protection met een persistente keyring onder data/keys, of expliciet Api:KeyRingPath. Cursors zijn ook aan actor, route/job, limiet en filters gebonden; vervolgpagina’s verlengen de oorspronkelijke vervaltijd niet. Deze oplossing is op SQLite en na een nieuwe appinstantie gecontroleerd. De assets-cursor bevat daarnaast de beschermde snapshotvector en is gebonden aan actor, limiet, alle genormaliseerde filters en die vector (B05, gecontroleerd met een publicatiewissel tussen pagina's). Geen offset die tijdens publicatie van betekenis verandert.

GeoJSON gebruikt een standaard FeatureCollection plus metadata als toegestaan extra member; een volgende pagina wordt via een Link-header met rel=next aangeboden. Die link bevat de vereiste filters/cursor. Feature.id is de asset-GUID; properties bevatten jobId, sourceRecordId, operator, sourceDataset, mappingVersion, discipline, assetType, voltageClass, voltageKv en material. Assets-API en jobexport delen deze opbouw; alleen de Development-proefmapper heeft nog een kleinere properties-set.

## Bbox en inzichten

De lees-bbox is WGS84: west,zuid,oost,noord in longitude/latitude. Alle waarden zijn eindig; west < oost en zuid < noord. Voor deze Nederlandse demo liggen longitude tussen 3 en 8 en latitude tussen 50 en 54; iedere span is maximaal 0.1 graad. Antimeridiaan en nuloppervlak zijn niet toegestaan. Ongeldige of te grote bbox geeft 400/INVALID_BBOX.

Een bbox selecteert opgeslagen volledige geometrieën met intersects. Hij knipt de kaart-/exportgeometrie niet af. Alleen een kopie voor dichtheidsberekening wordt op het naar RD getransformeerde analysegebied afgeknipt.

GET /insights gebruikt dezelfde gepubliceerde snapshotkeuze en leesfilters. Het antwoord maakt onderscheid tussen:

- importQuality: oorspronkelijke kwaliteitscounters van de volledige import, inclusief gelezen en afgekeurde records;
- selection: aantallen en mix van de gekozen geaccepteerde assets;
- density: geknipte lengte in meter, analyseoppervlak in km² en meter per km², met de gebruikte gebiedsdefinitie.

Een kaartbbox mag niet worden gebruikt om de volledige importkwaliteit als gebiedsgebonden kwaliteit voor te stellen. Percentages met noemer nul en niet gemeten waarden zijn null met een verklaring. Zonder bbox kan een afzonderlijk Liander-/Enexis-profiel zijn vaste RD-selectie gebruiken; Stedin heeft standaard geen analysegebied. Bij meerdere verschillende gebieden zonder expliciete bbox is gezamenlijke dichtheid null.

Gebouwde invulling (B05), bewust strenger: met bbox is het analysegebied per bron de doorsnede van bbox en vaste RD-bronselectie, zodat gebied buiten de import de dichtheid niet verdunt. density.bySource geeft per snapshot de uitkomst; density.combined is alleen gevuld bij precies één gekozen snapshot, anders null/MULTIPLE_SOURCE_AREAS. Verklaringen staan als codes in notes en nullReason: NOT_MEASURED, ZERO_DENOMINATOR, NO_SNAPSHOT, NO_ANALYSIS_AREA, AREA_OUTSIDE_SOURCE_SELECTION, MULTIPLE_SOURCE_AREAS, SELECTIONS_NOT_COMPARABLE, IMPORT_QUALITY_COVERS_FULL_IMPORT en MATERIAL_FILTER_EXCLUDES_UNKNOWN. Sinds B06 meldt SELECTIONS_MAY_OVERLAP dat voor één netbeheerder meer dan één snapshot gekozen is (sample en gebied): die kunnen overlappen, zodat dezelfde lijn dubbel kan meetellen. Een gebiedssnapshot gebruikt zijn RD-kader als vaste bronselectie voor de dichtheid. GET /insights kiest per verzoek opnieuw de publicatie (of jobId) en geeft de gekozen snapshots terug. Zie [B05](../backend/docs/b05-inzichten.md) voor velden en grenzen.

## Belangrijke foutcodes

INVALID_REQUEST, INVALID_BBOX, AREA_TOO_LARGE, AREA_REQUIRED, AREA_NOT_ALLOWED, SELECTION_TOO_LARGE, INVALID_CURSOR, SOURCE_UNAVAILABLE, SOURCE_FILES_MISSING, MAPPING_VERSION_UNSUPPORTED, QUEUE_FULL, IDEMPOTENCY_CONFLICT, INVALID_JOB_STATE, CANCEL_TOO_LATE, RESULT_NOT_AVAILABLE, SOURCE_HTTP_ERROR, SOURCE_INVALID_RESPONSE, JOB_TIMEOUT en WORKER_INTERRUPTED.

De UI toont veilige uitleg en traceId; geen ongefilterde exceptiontekst. De jobs-/bronnen-/export-/audit-, assets-/inzichten- en aanmeldroutes zijn gebouwd en met HTTP-integratietests gecontroleerd. OpenAPI wordt alleen in Development gegenereerd. Buiten Development (het releaseartifact) geven /dev en /openapi 404.


## Praktische status van beschikbaarheid en exports

Beschikbaarheid in de catalogus is advies op basis van lokale configuratie/bestandsaanwezigheid, geen online bronprobe of volledige inhoudsvalidatie. Een bekend profiel kan duurzaam worden ingepland; ontbrekende of later verdwenen bestanden sluiten die poging veilig af. Een idempotente herhaling blijft dezelfde geaccepteerde job teruggeven. Een ongeldige profielnaam geeft 400/SOURCE_UNAVAILABLE.

Errors worden bij succesvolle resultaatopslag vastgelegd. Een afgebroken poging kan geen definitieve quarantainesnapshot hebben: de CSV-export bevat dan alleen de header; de veilige jobfout staat in JobDetailDto.errorCode. Dat bewijst niet dat de oorspronkelijke bron foutloos was. Queued/Running hebben nog geen beschikbare error-CSV.

Retry en cancel ontvangen geen JSON-body; onverwachte body-inhoud geeft 400. JSON-create weigert onbekende velden. Lege/ongeldige cursors worden afgekeurd. Health-readiness controleert verbinding en openstaande migraties met een cancellationbudget, zonder bronaanroepen; liveness raakt de database niet.
