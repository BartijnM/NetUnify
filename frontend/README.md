# Frontend NetUnify

## Status — 10 december 2026 (features/frontend-basis)

De frontendbasis (F01) is gebouwd: React 19.3.1, TypeScript 7.0.2, Vite 8.4.2 en React Router 8.5.4, met exact vastgelegde versies en package-lock.json. Gecontroleerd met Node 24.21.0 en npm 12.2.2. ArcGIS Maps SDK volgt in features/frontend-kaart-inzichten.

Aanwezig:

- Layout met skiplink, hoofdnavigatie (aria-current), focus naar de hoofdinhoud na navigatie, een Menu-knop met aria-expanded op smalle schermen en een **altijd zichtbare casusgrens** in kop en voet.
- Herbruikbare API-client (src/api): cookies alleen op dezelfde origin, geen cache, CSRF-token uit /api/v1/auth/csrf voor mutaties (één vernieuwing bij CSRF_INVALID), Idempotency-Key, Problem Details als ApiError met veilige code en traceId, Retry-After, en Link-header-paginering die alleen relatieve /api/v1/-paden accepteert. Getypeerde DTO's voor jobs, bronnen, assets en inzichten.
- Sessiestatus via GET /api/v1/auth/me: aangemeld (naam/rol), niet aangemeld (401) of **aanmelding nog niet beschikbaar** (404, tot I01). De UI kan zelf geen identiteit of rol kiezen; de server blijft leidend.
- Overzicht met echte broncatalogus en huidige publicatie/kwaliteit uit GET /insights, met laad-, fout- (met trace-ID en opnieuw proberen), leeg- en 401-toestand. Onbekende waarden worden als onbekend/n.v.t. getoond, nooit als 0.
- Kaart is een eerlijk gelabelde plek voor de volgende branch, zonder fictieve gegevens. Een pagina met bronnen en beperkingen en een nette 404-pagina.

## Jobs (features/frontend-jobs, F03 en F04)

- **Jobslijst** (/jobs): echte jobs uit GET /api/v1/jobs met status, tijden en tellingen (gelezen / opgeslagen / quarantaine). Ontbrekende tellingen heten "nog geen tellingen", tellingen van actieve jobs zijn "(voorlopig)". Filters voor bron en status staan in de URL; alleen bekende waarden worden gebruikt en een filterwissel begint weer bij de eerste pagina. "Meer jobs laden" volgt de cursor; een verlopen cursor (INVALID_CURSOR) laadt de eerste pagina opnieuw. Zolang er actieve jobs zichtbaar zijn en alleen de eerste pagina geladen is, ververst de lijst elke 5 s stil.
- **Import starten** (alleen Admin zichtbaar; de server blijft leidend): keuze uit de toegestane bronprofielen, onbeschikbare profielen uitgeschakeld, met vaste selectie en mappingversie zichtbaar vóór starten. Eén Idempotency-Key per bedoelde aanvraag: dezelfde sleutel bij opnieuw versturen na een netwerkfout of 429, een nieuwe bij een ander profiel, na succes of na IDEMPOTENCY_CONFLICT/MAPPING_VERSION_UNSUPPORTED. Dubbel klikken leidt tot één POST. Na 202 opent het jobdetail.
- **Jobdetail** (/jobs/:id): pollt elke 2 s zolang de job wacht of loopt en stopt bij een eindstatus; bij een tijdelijke pollfout blijft de laatst bekende stand zichtbaar. Toont tijden, voorlopige of definitieve tellingen, een geregistreerd annuleringsverzoek, veilige uitleg bij jobfoutcodes, de koppeling naar de vorige poging en of er een resultaat is. Quarantaine (bronrecordnummer, bron-ID, reden) wordt pas na afronding geladen; bij een niet-geslaagde poging staat erbij dat dat niet betekent dat de bron foutloos was. De auditlog is gepagineerd en ververst bij statuswissels.
- **Annuleren en retry** (alleen Admin): annuleren vraagt eerst om bevestiging en toont daarna de serverstatus (geannuleerd, of een verzoek terwijl de job nog loopt); CANCEL_TOO_LATE en INVALID_JOB_STATE leiden tot een melding en het opnieuw lezen van de job. Retry maakt een nieuwe job met een eigen Idempotency-Key per bronjob en opent die; de nieuwe job linkt naar de vorige poging.

Pollintervallen staan in src/jobs/timing.ts; tests verkorten ze.

De productiebouw wordt later door ASP.NET Core vanaf dezelfde origin geserveerd (b01-integratie/I02). Tijdens ontwikkeling gebruikt Vite een expliciete proxy voor alleen /api en /health naar http://localhost:5216 (aanpasbaar met NETUNIFY_API_ORIGIN); er is geen CORS-configuratie.

## Starten en controleren

Voer uit in **PowerShell** vanuit frontend/ (in Git Bash kan een afwijkende schijfletternotatie Vitest dubbel laden; dan meldt Vitest "failed to find the current suite"):

~~~powershell
npm ci
npm test
npm run build
npm run dev
~~~

npm run build voert eerst de strikte typecheck uit en schrijft naar frontend/dist (buiten Git). npm run dev start http://localhost:5173; start de API daarnaast met het http-profiel. Tot I01 toont de UI terecht "niet aangemeld" omdat de beveiligde API 401 geeft.

## Uitgevoerde controles (assistent, 10 december 2026)

- 20 geslaagde Vitest-tests (jsdom): API-client (querystring, Link-header, same-origin, Problem Details, ongeldige foutinhoud, netwerkfout, annulering, CSRF eenmalig en één vernieuwing, Idempotency-Key, Retry-After) en app (casusgrens, skiplink, toetsenbordnavigatie met focus, mobiel menu, 404, overzicht met beschikbaarheid/publicatie/null, lege catalogus, 401 met I01-uitleg, anonieme sessie, foutherstel, onbereikbare server).
- Typecheck en productiebuild zonder fouten; npm audit: 0 bekende kwetsbaarheden.
- Rooktest met een echte API (tijdelijke SQLite-database, worker uit, geen bronaanroepen) achter de Vite-proxy: pagina en SPA-route 200; /health/live en /ready 200; /api/v1/sources en /assets 401 als problem+json; /auth/me 404; CSRF-cookie gezet.
- Headless Edge-screenshots op 1280 en 600 px: navigatie, Menu-knop, casusgrens en foutmelding passen zonder horizontale overflow. Headless Edge dwingt minimaal 496 px af; een echte telefoon is niet getest.

Aanvullend op features/frontend-jobs (assistent, 10 december 2026):

- 38 geslaagde Vitest-tests in totaal (18 nieuw in src/jobs/jobs.test.tsx), vijf keer achter elkaar zonder fouten. Ze gebruiken vaste nep-API-antwoorden; er is geen bron aangeroepen en dit is geen live broncontrole.
- Typecheck en productiebuild zonder fouten; npm audit: 0 bekende kwetsbaarheden.
- Niet uitgevoerd: een browserflow met echte jobs. Zonder aanmelding (I01) geeft de API terecht 401, en de UI kiest zelf geen rol. Dit volgt in b01-integratie (F08).

De testidentiteit bestaat alleen als nep-fetch in src/test/fakeApi.ts; de app bevat geen authbypass.

## Schermen

| Scherm | Gedrag |
| --- | --- |
| Overzicht | Laatste publicatie per bron, datakwaliteit, ontbrekende bronnen en bekende beperkingen |
| Jobs | Paginering, statusfilters, tijden, tellingen en detail met audit/quarantaine |
| Import starten | Admin kiest een toegestaan bronprofiel en ziet vaste selectie en mappingversie vóór starten |
| Jobdetail | Progress, verzoek tot annuleren, retry en (vanaf frontend-export) exports met duidelijke statusregels |
| Kaart en inzichten | Bronlagen, bron-/spannings-/materiaalfilters, selectiegebied, popup met herleidbaarheid en kwaliteit |

Bij Running staat de UI niet gelijk aan een afgeronde publicatie. Bij annuleren wordt eerst het verzoek getoond; de eindstatus verschijnt pas nadat de backend die vastlegt. Retry is een nieuwe job, zichtbaar gekoppeld aan de vorige.

## Identity en API

De lokale demo gebruikt accounts met gehashte wachtwoorden, een HttpOnly-authcookie en CSRF-token voor mutaties. De server bepaalt Analyst/Admin; de UI gebruikt de rol alleen voor zichtbaarheid. Inloggegevens worden via setup aangemaakt, zonder standaardwachtwoord in Git. De frontend bewaart geen authgeheimen in localStorage. De API dwingt rechten en CSRF opnieuw af en retourneert veilige Problem Details. Dit wordt in de beveiligingsbranch gebouwd; Entra staat alleen in het optionele Azure-plan.

De jobsschermen tonen uitsluitend jobs uit de API. Nepantwoorden bestaan alleen in de tests en worden niet als echte imports of opleverbewijs weergegeven.

## Kaart en presentatie

Gebruik de eigen GeoJSON-lagen in WGS84 en bronattributie. De ArcGIS SDK ondersteunt een [OpenStreetMapLayer](https://developers.arcgis.com/javascript/latest/references/core/layers/OpenStreetMapLayer/). Een OSM-achtergrond is een keuze onder de voorwaarden van de tegelprovider, geen onbeperkte gratis tegelgarantie. Geen offline/bulk-tegeldownloads. Als een achtergrond niet beschikbaar is blijven eigen lagen en een foutmelding beschikbaar; betaalde ArcGIS-diensten worden niet stilzwijgend ingeschakeld.

Materialen en exacte spanningen die onbekend zijn worden als onbekend getoond. Verschillende brongebieden of spanningsklassen krijgen geen misleidende ranglijst.

**Geen KLIC en geen informatie voor graafveiligheid** blijft zichtbaar, ook op kleine schermen.

## Controles

Componenttests voor toegestane acties, null/lege resultaten en foutweergave. Browsertests voor aanmelden met testidentity, jobs, cancel/retry, kaartselectie en export. Aanmelden met echte lokale accounts, 401/403, CSRF, uitloggen en het lokale releaseprofiel worden apart gecontroleerd. Azure-aanmelding is geen vereiste.

Zie [frontend-TODO](TODO.md), [API-contract](../docs/api-contract.md) en [afrondingsplan](../docs/afrondingsplan.md).

## Technische bronnen

[React met een buildtool](https://react.dev/learn/build-a-react-app-from-scratch) en [Vite](https://vite.dev/guide/) ondersteunen de gekozen clientopzet naast de bestaande API. Voor OSM-tegels geldt de [tegelgebruiksrichtlijn](https://operations.osmfoundation.org/policies/tiles/): juiste HTTPS-URL, zichtbare attributie, browserreferer, normale caching en geen bulk/offline-download. De tegelachtergrond is vervangbaar en best-effort.
