# B04 — Jobs-API, exports en audit

## Status — 10 december 2026

B04 is afgerond voor de drie vastgelegde beperkte bronprofielen en lokale SQLite-opslag. De assistent heeft de volledige suite uitgevoerd: **419 geslaagd, 0 mislukt, 1 overgeslagen (420 totaal)**. De 367 bestaande geslaagde tests blijven slagen; 52 nieuwe API-/cursor-/exportcontroles slagen. De optionele live SQL Server-providercontracttest blijft overgeslagen zonder testserver.

Geen live broncontrole is herhaald. Tests gebruiken tijdelijke SQLite-databases, vaste HTTP-antwoorden en shapefiles. De echte Stedin-componenten ontbreken nog in data/stedin; de bestaande download is niet opnieuw geïmporteerd.

## Actuele routes

Alle onderstaande routes vallen onder /api/v1 en vereisen Analyst of Admin om te lezen. Muteren vereist Admin plus een geldig X-CSRF-TOKEN.

| Route | Gedrag |
| --- | --- |
| GET /sources | Drie bronprofielen, vaste selectie, mapping, beschikbaarheid en bronvermelding |
| GET /jobs | Echte opgeslagen jobs, operator-/statusfilter, items/nextCursor |
| POST /jobs | 202 na duurzame acceptatie; Idempotency-Key verplicht |
| GET /jobs/{id} | Detail, tijden, tellingen, voorlopigheid, selectie, retry en veilige foutcode |
| POST /jobs/{id}/cancel | 202 voor opgeslagen verzoek/annulering; beëindigt niet fictief een nog draaiende bron |
| POST /jobs/{id}/retry | Nieuwe poging met RetryOf; Idempotency-Key verplicht |
| GET /jobs/{id}/errors | Gepagineerde definitieve quarantaine wanneer beschikbaar |
| GET /jobs/{id}/audit | Gepagineerde veilige jobgebeurtenissen |
| GET /jobs/{id}/exports/assets | Volledige geaccepteerde lijnen van een geslaagde poging als WGS84-GeoJSON |
| GET /jobs/{id}/exports/errors | Gequote UTF-8 CSV voor een afgesloten poging |
| GET /auth/csrf | Anonieme antiforgerybootstrap; dit is nog geen login |

GET /health/live en /health/ready vallen buiten /api/v1 en zijn anoniem. De Development-proefroutes blijven uitsluitend in Development. GET /assets en GET /insights volgen in B05.

## Toegang nu en later

Cookie-authenticatie, serverpolicies en CSRF op mutaties zijn aangesloten. De app accepteert geen willekeurige roleheaders. **De lokale gebruikersdatabase en login/me/logout volgen in I01.** Tot die tijd geeft de gewone doel-API zonder geldige sessie 401; er is geen in de repo ingebouwd demowachtwoord.

De integratietests registreren een eigen identiteit uitsluitend binnen WebApplicationFactory. Een Production-controle zonder die registratie bewijst dat testheaders geen toegang geven. Tests controleren afzonderlijk 401, Analyst 403 bij mutaties, ontbrekende identiteit/rol, ontbrekend CSRF en een token van een andere identiteit. Dit is bewijs van policies en CSRF, geen gerealiseerde loginvoorziening.

## Invoer, acceptatie en fouten

POST /jobs ontvangt alleen sourceProfile en optioneel mappingVersion. Onbekende JSON-velden worden geweigerd. Vrije bronbboxen en landelijke imports zijn niet toegevoegd. Retry en cancel gebruiken geen body; retry kopieert de vastgelegde broncontext.

Een actor-/aanvraaggebonden Idempotency-Key is verplicht voor create/retry. Dezelfde bedoelde aanvraag geeft hetzelfde job-ID terug, ook bij gelijktijdige herhaling of een inmiddels volle queue. Andere inhoud onder dezelfde key geeft 409. Volle queue geeft 429 met Retry-After: 10. De response volgt na databaseacceptatie en wacht niet op de worker.

Bronbeschikbaarheid is een advies/momentopname: bij Stedin worden de vijf lokale componenten op aanwezigheid gecontroleerd. Er is geen remote livenessprobe en geen PRJ/CPG/hashcontrole in de catalogus. Een bekende opdracht kan worden ingepland en daarna veilig falen wanneer de bron niet beschikbaar blijkt. Dit voorkomt dat een herhaalde geaccepteerde opdracht door een inmiddels verdwenen bron een ander resultaat krijgt.

Fouten zijn application/problem+json met veilige code en traceId. Onbekende jobs geven 404, ongeldige invoer 400, verboden overgangen 409. Geen exceptiontekst, lokaal pad, connectionstring of bronantwoord in het antwoord. API-fouten zijn niet cachebaar. Createrequests zijn op de echte server begrensd tot 16 KiB.

## Paginering en sleutels

Jobs, errors en audit hebben standaard limit 50, maximaal 200. Databasequeries lezen hoogstens limit + 1 rijen. Keysetpaginering gebruikt tijd/recordnummer en een binaire canonieke GUID-tekst als tiebreaker; geen veranderlijke offset.

Cursors zijn met Data Protection beschermd en gebonden aan actor, lijst/route, job, limiet en filters. Ze verlopen maximaal 30 minuten na de eerste cursor; vervolgpagina's verlengen die tijd niet. Lege, gewijzigde, verlopen of verkeerd gebruikte cursors geven 400/INVALID_CURSOR.

De keyring staat standaard privé onder data/keys, buiten Git/wwwroot; Api:KeyRingPath kan een expliciete persistente map aanwijzen. Behoud die map bij een herstart en bescherm lokale bestandstoegang. Het wisselen/verliezen van sleutels kan bestaande cookies/cursors ongeldig maken. De keyring wordt nooit naar de browser geëxporteerd.

Jobs en audit blijven live lijsten: statusfilters en nieuwe gebeurtenissen kunnen tijdens bladeren veranderen. De versievaste assets-paginering hoort bij B05.

## Exports en betekenis van lege gegevens

GeoJSON gebruikt volledige opgeslagen lijnen en een afzonderlijke WGS84-kopie. Alle properties voor herleidbaarheid, mappingversie en optionele spanning/materiaal zijn aanwezig; onbekend blijft null. Een lege succesvolle import levert een lege beschikbare FeatureCollection. Er is geen root-crs-member.

De CSV bevat jobId, recordNumber, sourceRecordId en reasonCode. Alle cellen worden gequote; quotes worden verdubbeld en mogelijke spreadsheetformules krijgen een veilige tekstprefix. Bestandsnamen worden uitsluitend uit servergegenereerde job-ID's opgebouwd.

Een afgebroken poging heeft mogelijk geen definitief quarantaineresultaat. De error-CSV bevat dan alleen de header; de oorzaak staat veilig in de jobfoutcode. Dat betekent niet dat de bron foutloos was. Queued/Running geven voor exports 409; een onbekende job blijft 404. Exports/audit zijn ook voor bezitters van een GUID geautoriseerd.

## Controleren

Voer vanuit de reporoot uit:

~~~powershell
dotnet restore backend/NetUnify.Api.Tests/NetUnify.Api.Tests.csproj
dotnet test NetUnify.sln --no-restore --verbosity minimal
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --storage-action=migrate
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http
~~~

De solution bevat API en tests en maakt de echte entrypointintegratietests vindbaar. Databasemigratie blijft expliciet. De worker vereist een gemigreerd schema.

~~~powershell
Invoke-RestMethod 'http://localhost:5216/health/live'
Invoke-RestMethod 'http://localhost:5216/health/ready'
~~~

De gewone jobs-API geeft tot I01 zonder sessie 401. De Development-jobproef blijft bruikbaar en start bij POST daadwerkelijk een live Liander-import; automatische API-tests doen dat niet.

Uitgevoerd: 202/400/401/403/404/409/429, idempotentie/concurrentie/queue, echte opgeslagen jobs, cancel/retry/history, workerflow met fixture, filters, gelijke sorteertijdstempels, keysetpagina's, gewijzigde/verlopen cursors, nieuwe appinstantie met dezelfde sleutels, errors/audit, nulresultaat, veilige CSV, WGS84-kopie en health. Definitieve build/test zonder compiler-/analyzerwaarschuwingen. NuGet-audit rapporteerde geen bekende kwetsbare projectafhankelijkheden na toevoeging van het officiële testpakket.

De testopzet volgt [Microsofts integratietestdocumentatie](https://learn.microsoft.com/en-us/aspnet/core/test/integration-tests?view=aspnetcore-10.0). De NetUnify-specifieke garanties worden door de uitgevoerde tests bewezen; een SQLite-test is geen live SQL Server-bewijs.

## Vervolg

features/b05-inzichten bouwt de assets-/inzichten-API met versievaste paginering, bbox, kwaliteit/mix en dichtheid. Daarna volgen frontend, lokale aanmelding, integratie, CI en demo. Azure blijft een optioneel document.

**Geen KLIC en geen informatie voor graafveiligheid.**
