# Frontend NetUnify

## Status — 10 december 2026 (features/frontend-basis)

De frontendbasis (F01) is gebouwd: React 19.3.1, TypeScript 7.0.2, Vite 8.4.2 en React Router 8.5.4, met exact vastgelegde versies en package-lock.json. Gecontroleerd met Node 24.21.0 en npm 12.2.2. ArcGIS Maps SDK volgt in features/frontend-kaart-inzichten.

Aanwezig:

- Layout met skiplink, hoofdnavigatie (aria-current), focus naar de hoofdinhoud na navigatie, een Menu-knop met aria-expanded op smalle schermen en een **altijd zichtbare casusgrens** in kop en voet.
- Herbruikbare API-client (src/api): cookies alleen op dezelfde origin, geen cache, CSRF-token uit /api/v1/auth/csrf voor mutaties (één vernieuwing bij CSRF_INVALID), Idempotency-Key, Problem Details als ApiError met veilige code en traceId, Retry-After, en Link-header-paginering die alleen relatieve /api/v1/-paden accepteert. Getypeerde DTO's voor jobs, bronnen, assets en inzichten.
- Sessiestatus via GET /api/v1/auth/me: aangemeld (naam/rol), niet aangemeld (401), verlopen of onbekend (server onbereikbaar). De UI kan zelf geen identiteit of rol kiezen; de server blijft leidend. Aanmelden en afmelden zijn sinds features/i01-beveiliging gebouwd (zie hieronder).
- Overzicht met echte broncatalogus en huidige publicatie/kwaliteit uit GET /insights, met laad-, fout- (met trace-ID en opnieuw proberen), leeg- en 401-toestand. Onbekende waarden worden als onbekend/n.v.t. getoond, nooit als 0.
- Een pagina met bronnen en beperkingen en een nette 404-pagina.

## Jobs (features/frontend-jobs, F03 en F04)

- **Jobslijst** (/jobs): echte jobs uit GET /api/v1/jobs met status, tijden en tellingen (gelezen / opgeslagen / quarantaine). Ontbrekende tellingen heten "nog geen tellingen", tellingen van actieve jobs zijn "(voorlopig)". Filters voor bron en status staan in de URL; alleen bekende waarden worden gebruikt en een filterwissel begint weer bij de eerste pagina. "Meer jobs laden" volgt de cursor; een verlopen cursor (INVALID_CURSOR) laadt de eerste pagina opnieuw. Zolang er actieve jobs zichtbaar zijn en alleen de eerste pagina geladen is, ververst de lijst elke 5 s stil.
- **Import starten** (alleen Admin zichtbaar; de server blijft leidend): keuze uit de toegestane bronprofielen, onbeschikbare profielen uitgeschakeld, met vaste selectie en mappingversie zichtbaar vóór starten. Eén Idempotency-Key per bedoelde aanvraag: dezelfde sleutel bij opnieuw versturen na een netwerkfout of 429, een nieuwe bij een ander profiel, na succes of na IDEMPOTENCY_CONFLICT/MAPPING_VERSION_UNSUPPORTED. Dubbel klikken leidt tot één POST. Na 202 opent het jobdetail.
- **Jobdetail** (/jobs/:id): pollt elke 2 s zolang de job wacht of loopt en stopt bij een eindstatus; bij een tijdelijke pollfout blijft de laatst bekende stand zichtbaar. Toont tijden, voorlopige of definitieve tellingen, een geregistreerd annuleringsverzoek, veilige uitleg bij jobfoutcodes, de koppeling naar de vorige poging en of er een resultaat is. Quarantaine (bronrecordnummer, bron-ID, reden) wordt pas na afronding geladen; bij een niet-geslaagde poging staat erbij dat dat niet betekent dat de bron foutloos was. De auditlog is gepagineerd en ververst bij statuswissels.
- **Annuleren en retry** (alleen Admin): annuleren vraagt eerst om bevestiging en toont daarna de serverstatus (geannuleerd, of een verzoek terwijl de job nog loopt); CANCEL_TOO_LATE en INVALID_JOB_STATE leiden tot een melding en het opnieuw lezen van de job. Retry maakt een nieuwe job met een eigen Idempotency-Key per bronjob en opent die; de nieuwe job linkt naar de vorige poging.

Pollintervallen staan in src/jobs/timing.ts; tests verkorten ze.

## Kaart en inzichten (features/frontend-kaart-inzichten, F05 en F06)

/kaart gebruikt **ArcGIS Maps SDK for JavaScript 5.2.13** (@arcgis/core, exact vastgelegd). De kaart is een aparte, lui geladen chunk; de rest van de app blijft even groot.

- **Geen Esri-CDN of -sleutel.** De ArcGIS-assets (workers, vertalingen) worden door Vite zelf geserveerd onder /arcgis-assets (in dev uit node_modules, alleen bestanden binnen die map) en bij de build naar dist/arcgis-assets gekopieerd (ca. 49 MB, buiten Git). Er wordt geen API-sleutel gebruikt en geen betaalde Esri-dienst aangeroepen. Bij npm install blokkeert npm het postinstall-script van @vaadin/vaadin-usage-statistics (een ArcGIS-afhankelijkheid met gebruiksstatistiek); dat is zo gelaten.
- **Achtergrond:** OpenStreetMap-tegels via https://tile.openstreetmap.org met zichtbare attributie; best-effort, geen bulk- of offline-download. Is de tegelserver onbereikbaar, dan meldt de pagina dat en blijven de eigen lagen zichtbaar.
- **Bronlagen:** Liander, Enexis en Stedin als aparte lagen met verschillende kleur én lijnstijl, aan/uit te zetten, met aantal en zoomknop. De selecties zijn ca. 200 × 200 m en liggen ver uit elkaar; uitgezoomd toont iedere bron een marker (cirkel/vierkant/ruit) zodat hij vindbaar blijft.
- **Gegevens:** GET /assets in pagina's van 1000 via de Link-header, maximaal 16 pagina's (sinds B06; was 10 × 200); daarboven meldt de pagina dat de kaart is afgekapt. GET /insights met dezelfde filters. Lezen kaart en inzichten verschillende snapshots (publicatiewissel tijdens laden), dan volgt een melding met opnieuw laden.
- **Filters** (in de URL, alleen geldige waarden): bron, spanningsklasse, materiaal (exacte waarde uit de gezien mix), gebied en jobId. "Gebruik huidige kaartuitsnede" maakt van de kaartuitsnede een WGS84-bbox met zes decimalen, naar binnen afgerond; een uitsnede groter dan 0,1 graad of buiten Nederland wordt geweigerd met uitleg, niet stil verkleind. Het gekozen gebied staat als stippellijn op de kaart.
- **Popup** per lijn met bronrecord, netbeheerder, dataset, type, spanningsklasse, kV, materiaal, mappingversie en importjob; onbekend blijft "onbekend". Inhoud wordt als DOM-tekst gebouwd, niet als HTML uit brondata.
- **Toegankelijk alternatief:** een uitklapbare tabel met de zichtbare assets en per regel "Toon op kaart" (zoomt en opent de popup). Kan de kaart niet laden (bijvoorbeeld geen WebGL2), dan blijven tabel, bronnen en inzichten werken.
- **Bronnen en versies:** per gekozen snapshot de dataset, spanningsklasse, selectie, mappingversie, ophaal-, bron- en publicatiedatum (ontbrekende brondatum = onbekend), huidig of historisch, importjob en bronattributie. Vanuit een geslaagde job opent "Bekijk deze poging op de kaart" /kaart?jobId=….
- **Export op de kaart:** iedere bronversie heeft "GeoJSON van deze import"; de kaart zegt erbij dat dit de volledige import is, niet de gefilterde selectie.
- **Inzichten:** selectie (aantal, volledige lijnlengte, mix per netbeheerder, spanningsklasse, exacte kV en materiaal, onbekend apart), dichtheid per bron en gezamenlijk met analysegebied, en importkwaliteit per import. Ieder null-getal toont de reden (niet gemeten, noemer nul, geen analysegebied, gebied buiten bronselectie, meerdere bronnen). Het scherm zegt expliciet dat importkwaliteit de volledige import betreft en dat selecties niet als volledige netten vergelijkbaar zijn.

### Gebiedsimport (features/b06-gebiedsimport, F10)

- **Importeer dit gebied** (alleen Admin, src/map/AreaImport.tsx): één knop per gebiedsprofiel uit de catalogus (areaSelection). Het paneel toont de geschatte oppervlakte van de kaartuitsnede (toImportArea in model.ts). Te groot, met 3% marge voor het grotere RD-kader van de server, of buiten Nederland: knoppen uit, met uitleg. De grootte wordt eerst gecontroleerd, zodat uitgezoomd "zoom verder in" verschijnt. De aanvraag stuurt sourceProfile, mappingVersion en bbox mee, met één Idempotency-Key per bron en gebied; na een netwerkfout wordt dezelfde sleutel gebruikt. Na 202 opent het jobdetail. Serverweigeringen (AREA_TOO_LARGE, INVALID_BBOX) en SELECTION_TOO_LARGE hebben een eigen Nederlandse uitleg.
- **Jobs:** gebiedsprofielen staan niet tussen de radioknoppen; een tekst verwijst naar de kaart en noemt de grenzen.
- **Meerdere publicaties per bron:** bronkaarten, kwaliteitskaarten en dichtheidsrijen van een gebiedsprofiel heten "Liander (gebied)" enz. De selectie heet daar "Gekozen" in plaats van "Vaste" (isAreaProfile in format.ts, op de profielnaam -gebied). De laagtelling telt alle snapshots van een netbeheerder samen. SELECTIONS_MAY_OVERLAP krijgt een uitleg over dubbel meetellen.
- **Kaartlagen:** zonder features maakt de kaart geen (lege) lagen meer aan. Die werden direct vervangen terwijl ArcGIS ze nog laadde, wat soms een onafgevangen AbortError gaf.
- **Controles door de assistent (11 december 2026):** typecheck, 78 Vitest-tests (7 nieuw), npm run e2e 14 van 14, met een nieuwe browsertest voor een gebiedsimport met vaste testantwoorden. Daarnaast een browsercontrole in headless Edge op een tijdelijke datamap met echte gebiedsimports. De kaart met 8894 lijnen laadde in ongeveer 5 s. Een UI-import van Stedin rond Utrecht (±12,6 km²) mislukte terecht met SELECTION_TOO_LARGE. Op 600 en 390 px was er geen horizontale scroll, en na de laagcorrectie waren er geen paginafouten.

De productiebouw (frontend/dist) wordt door ASP.NET Core vanaf dezelfde origin geserveerd; zie [Integratie en browsertests](#integratie-en-browsertests-featuresb01-integratie-f08). Tijdens ontwikkeling gebruikt Vite een expliciete proxy voor alleen /api en /health naar http://localhost:5216 (aanpasbaar met NETUNIFY_API_ORIGIN); er is geen CORS-configuratie.

## Starten en controleren

Voer uit in **PowerShell** vanuit frontend/ (in Git Bash kan een afwijkende schijfletternotatie Vitest dubbel laden; dan meldt Vitest "failed to find the current suite"):

~~~powershell
npm ci
npm test
npm run build
npm run dev
~~~

Voor npm run dev moet de API draaien. Bij een nieuwe lokale database eerst eenmalig migreren (vanuit de reporoot, zie [backend/README](../backend/README.md#databasebeheer)); anders weigert de worker te starten:

~~~powershell
dotnet tool restore
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http -- --storage-action=migrate
dotnet run --project backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http
~~~

npm run build voert eerst de strikte typecheck uit en schrijft naar frontend/dist (buiten Git). npm run dev start http://localhost:5173; start de API daarnaast met het http-profiel. Zonder account toont de UI het aanmeldformulier; maak eerst eigen demoaccounts aan (zie [backend/README](../backend/README.md#lokale-accounts)).

## Uitgevoerde controles (assistent, 10 december 2026)

- 20 geslaagde Vitest-tests (jsdom): API-client (querystring, Link-header, same-origin, Problem Details, ongeldige foutinhoud, netwerkfout, annulering, CSRF eenmalig en één vernieuwing, Idempotency-Key, Retry-After) en app (casusgrens, skiplink, toetsenbordnavigatie met focus, mobiel menu, 404, overzicht met beschikbaarheid/publicatie/null, lege catalogus, 401 met I01-uitleg, anonieme sessie, foutherstel, onbereikbare server).
- Typecheck en productiebuild zonder fouten; npm audit: 0 bekende kwetsbaarheden.
- Rooktest met een echte API (tijdelijke SQLite-database, worker uit, geen bronaanroepen) achter de Vite-proxy: pagina en SPA-route 200; /health/live en /ready 200; /api/v1/sources en /assets 401 als problem+json; /auth/me 404; CSRF-cookie gezet.
- Headless Edge-screenshots op 1280 en 600 px: navigatie, Menu-knop, casusgrens en foutmelding passen zonder horizontale overflow. Headless Edge dwingt minimaal 496 px af; een echte telefoon is niet getest.

Aanvullend op features/frontend-jobs (assistent, 10 december 2026):

- 38 geslaagde Vitest-tests in totaal (18 nieuw in src/jobs/jobs.test.tsx), vijf keer achter elkaar zonder fouten. Ze gebruiken vaste nep-API-antwoorden; er is geen bron aangeroepen en dit is geen live broncontrole.
- Typecheck en productiebuild zonder fouten; npm audit: 0 bekende kwetsbaarheden.
- Niet uitgevoerd: een browserflow met echte jobs. Zonder aanmelding (I01) geeft de API terecht 401, en de UI kiest zelf geen rol. Dit volgt in b01-integratie (F08).

Aanvullend op features/frontend-kaart-inzichten (assistent, 10 december 2026):

- 54 geslaagde Vitest-tests in totaal (16 nieuw in src/map/map.test.tsx), drie keer achter elkaar. jsdom heeft geen WebGL; de tests vervangen alleen de ArcGIS-component door een nepkaart met hetzelfde contract en gebruiken vaste nep-API-antwoorden.
- Typecheck en productiebuild zonder fouten; npm audit: 0 bekende kwetsbaarheden.
- Visuele controle met een **tijdelijke harness** (vaste fixturelijnen, nep-API, daarna verwijderd) in headless Edge met softwarematige WebGL: lijnen, overzichtsmarkers, popup met markering, OSM-achtergrond met attributie en de lay-out op 1280 en 600 px. Het netwerklog bevatte alleen localhost en tile.openstreetmap.org (naast Edge's eigen achtergrondverkeer), geen Esri-servers. Path traversal op /arcgis-assets geeft 403. Dit is geen controle met echte brondata.
- Daarbij gevonden en opgelost: de Menu-knop op smalle schermen was sinds frontend-jobs onleesbaar (witte tekst op wit door de algemene knopstijl).
- Niet uitgevoerd: de kaart met echte gepubliceerde imports via de API; dat vraagt aanmelding (I01) en volgt in F08.

## Exports (features/frontend-export, F07)

Het jobdetail heeft een blok Exports, ook voor Analyst (de server staat lezen toe):

- **Assets (GeoJSON)** via GET /jobs/{id}/exports/assets: alleen bij een geslaagde poging met resultaat. Lopend: uitgeschakeld met "beschikbaar zodra deze poging is geslaagd"; mislukt/geannuleerd: uitgeschakeld met de uitleg dat een eerdere geslaagde publicatie geldig blijft.
- **Quarantaine (CSV)** via GET /jobs/{id}/exports/errors: bij iedere afgesloten poging; zonder records alleen de kopregel. Bij een mislukte of geannuleerde poging staat erbij dat dit geen definitieve controle van de bron is.

De knop haalt het bestand eerst via de API-client op (zelfde cookie, Problem Details, type-controle) en bewaart het daarna via een tijdelijke object-URL. Zo verschijnen 401, 403, 409 (bijvoorbeeld als de status intussen veranderde), netwerkfouten en een onverwacht inhoudstype als melding met trace-ID, in plaats van een JSON-foutpagina. De bestandsnaam komt uit Content-Disposition en wordt beperkt tot letters, cijfers, punt, streepje en underscore; anders geldt een vaste naam. Dubbel klikken haalt één keer op.

Visuele afwerking in deze branch: ruimte rond legenda's van formulierblokken, exportblokken als kaarten en een duidelijke scheiding boven Exports en Inzichten.

Aanvullend op features/frontend-export (assistent, 10 december 2026):

- 63 geslaagde Vitest-tests in totaal (8 nieuw in src/jobs/exports.test.tsx, 1 in src/map/map.test.tsx), drie keer achter elkaar; typecheck, build en npm audit (0) zonder fouten.
- Tijdelijke harness (nep-API met vaste antwoorden, daarna verwijderd) in headless Edge: beide downloads kwamen echt in de downloadmap met de servernaam en de juiste inhoud; schermafbeeldingen van geslaagd, lopend en mislukt op 1280 en 600 px.
- Niet uitgevoerd: downloaden van een echte import via de API; dat vraagt aanmelding (I01) en volgt in F08.

De testidentiteit bestaat alleen als nep-fetch in src/test/fakeApi.ts; de app bevat geen authbypass.

## Aanmelden (features/i01-beveiliging, F02)

- **Aanmeldformulier** op de plek van de pagina zelf: Overzicht, Jobs, jobdetail en Kaart vragen een sessie. Zonder sessie verschijnt het formulier en worden geen brongegevens opgevraagd; na aanmelden toont dezelfde route de pagina. "Bronnen en beperkingen" blijft openbaar. Dit is gebruiksgemak: de server weigert gegevens zonder geldige cookie en rol hoe dan ook.
- **Login** via POST /api/v1/auth/login met CSRF-token. Gebruikersnaam en wachtwoord gaan alleen in de body; de app bewaart niets in localStorage en de sessiecookie is HttpOnly. Onjuiste gegevens, onbekend, uitgeschakeld en geblokkeerd geven één algemene melding (met de waarschuwing dat herhaalde fouten tot een tijdelijke blokkade leiden); het wachtwoordveld wordt gewist en de melding krijgt focus. Bij 429 noemt de melding de wachttijd uit Retry-After. Dubbel klikken verstuurt één aanvraag.
- **CSRF per identiteit:** na aanmelden, afmelden en een verlopen sessie vergeet de client het token en haalt bij de volgende mutatie een nieuw op (de server bindt het token aan de identiteit).
- **Afmelden** in de kop (POST /api/v1/auth/logout met CSRF). De server beëindigt dan alle sessies van het account. Was de sessie al verlopen, dan eindigt de UI ook anoniem; is de server onbereikbaar, dan blijft de UI aangemeld met een melding.
- **Verlopen sessie:** geeft een gegevensverzoek 401 terwijl de UI nog een sessie had (30 minuten absolute duur, afgemeld in een ander tabblad, wachtwoord/rol gewijzigd), dan wordt de status "Sessie verlopen" en vraagt de pagina opnieuw om aanmelden.
- **Rollen:** Admin-knoppen (Import starten, annuleren, retry) zijn alleen zichtbaar voor Admin; 403 van de server blijft als melding zichtbaar.

Controles door de assistent (10 december 2026):

- 71 geslaagde Vitest-tests in totaal (8 nieuw in src/session/session.test.tsx, in StrictMode zoals de echte app; aangepaste 401-tests in app, jobs, kaart en exports), twee keer achter elkaar; typecheck en build zonder fouten. Nep-API met vaste antwoorden.
- **Echte rooktest** (tijdelijke SQLite-database en sleutelmap in de scratchpad, worker uit, geen bronaanroepen, eigen poorten 5299/5179, daarna verwijderd): migrate, twee accounts via de beheeropdracht met willekeurige wachtwoorden via stdin, API + Vite-proxy, headless Edge. Gecontroleerd: aanmeldformulier zonder sessie, onjuist wachtwoord (algemene melding, veld gewist), aanmelden als Analyst (geen Import starten) en Admin (wel zichtbaar, niet aangeklikt), sessiecookie niet leesbaar voor scripts, logout zonder CSRF-token 400, afmelden en herladen geeft weer het formulier, geen console-fouten, wachtwoorden niet als platte tekst in de database.
- Daarbij gevonden en opgelost: (1) in StrictMode bleef het formulier na een mislukte poging op "Bezig" staan (opruimlogica); (2) een via Windows PowerShell 5.1 gepipet wachtwoord kreeg een onzichtbare BOM vooraan, waardoor aanmelden onmogelijk was. De beheeropdracht leest stdin nu als UTF-8 zonder BOM.
- Niet uitgevoerd: een echte import via de UI (dat start een live bronaanroep) en kaart/export met echte gepubliceerde data; die volgen in b01-integratie (F08).

## Integratie en browsertests (features/b01-integratie, F08)

**Eén origin.** De API serveert de gebouwde frontend zelf: dezelfde cookie, CSRF en API zonder CORS. Lokaal in Development, vanuit frontend/:

~~~powershell
npm run build
dotnet run --project ../backend/NetUnify.Api/NetUnify.Api.csproj --launch-profile http
~~~

De app staat dan op http://localhost:5216 (pagina's, /api en /health). Zonder instelling gebruikt alleen Development frontend/dist als die map bestaat; buiten Development is Frontend:DistPath verplicht (zie [backend/README](../backend/README.md#frontend-op-dezelfde-origin)). npm run dev met de Vite-proxy blijft bruikbaar voor ontwikkelen.

**Browsertests** (Playwright 1.65.2, geïnstalleerde Microsoft Edge, axe-core 4.14.1), vanuit frontend/ in PowerShell:

~~~powershell
npm run e2e
~~~

Dit bouwt de frontend en start backend/NetUnify.E2EHost: de **echte API in Production** over HTTPS op https://localhost:5288 (eigen tijdelijk certificaat), met een tijdelijke SQLite-database en sleutelmap onder %TEMP%\NetUnify.E2E die na afloop worden verwijderd. Twee accounts (beheerder/Admin, analist/Analyst) krijgen per run een willekeurig wachtwoord; er staat geen wachtwoord in Git. Andere browser: NETUNIFY_E2E_CHANNEL (bijvoorbeeld chrome).

**Wat echt is en wat niet.** Jobs, worker, opslag, publicatie, inzichten, exports, cookies, CSRF, rollen, CSP en de gebouwde frontend zijn de echte code; er zijn geen fictieve jobs. Alleen de bronnen zijn vervangen: de HTTP-clients van Liander en Enexis krijgen **vaste antwoorden** (andere hosts geven een fout) en Stedin leest een **tijdelijk gegenereerde shapefile**. Dit is dus **geen live broncontrole** en zegt niets over de actuele bronnen. De browser kan alleen localhost bereiken; de OSM-achtergrond wordt bewust geblokkeerd, zodat ook de melding "achtergrond niet bereikbaar" wordt getest.

De drie specs lopen op volgorde in één run:

| Spec | Gecontroleerd |
| --- | --- |
| e2e/1-toegang | Zonder sessie aanmeldformulier, geen gegevensverzoeken, 401 van de API, beveiligingskoppen; onjuist wachtwoord; Analyst leest maar ziet geen importknop en krijgt 403 op een import met geldig CSRF-token; HttpOnly/Secure/SameSite=Strict-cookie; afmelden; mutatie zonder CSRF 400, ook als Admin |
| e2e/2-importflow | Liander via de UI: gelezen 6, geaccepteerd 5, quarantaine 1 (Bron-ID ontbreekt), audit, GeoJSON (WGS84, lengte vóór breedte) en CSV; Enexis-bronfout (503) wordt een mislukte job, retry is een nieuwe geslaagde poging met koppeling; Stedin eerste 3 actieve records; annuleren tijdens een lopende bronaanroep, de vorige publicatie blijft gelden; kaart met echte ArcGIS-rendering, 5/4/3 assets, tabel, onbekende kV, filter op bron, "Toon op kaart", inzichten en export per bronversie; verlopen sessie vraagt opnieuw om aanmelden |
| e2e/3-schermen | axe (WCAG 2.1 A/AA) op overzicht, jobs, geslaagde en mislukte job, kaart, bronnen en 404; 600 en 390 px zonder horizontale scroll, casusgrens zichtbaar, Menu met aria-expanded en focus |

Iedere test faalt bij een paginafout, een CSP-overtreding of een verzoek buiten localhost (behalve de geblokkeerde OSM-tegels). Eén uitzondering is gedocumenteerd in e2e/support.ts: een AbortError zonder stackframes uit een ArcGIS-worker wanneer een filter de lagen vervangt.

Controles door de assistent (10 december 2026):

- Na de laatste wijzigingen vier volledige runs achter elkaar: steeds 13 van 13 geslaagd. Tijdens het oplossen is één keer een download door de browser afgebroken ("download.path: canceled"); dat kwam in de negen latere runs met die test niet terug en de oorzaak is niet vastgesteld.
- 71 Vitest-tests, typecheck (app en e2e), build en npm audit (0) zonder fouten.
- Daarbij gevonden en opgelost in de app: (1) de CSP blokkeerde WebAssembly, waardoor de ArcGIS-kaart buiten Development grijs bleef: script-src staat nu 'wasm-unsafe-eval' toe (alleen WebAssembly, geen JavaScript-eval); (2) een kaart die niet kan starten bleef stil grijs en toont nu de melding dat tabel en inzichten beschikbaar blijven; (3) de knoppen "Toon op kaart" hadden een toegankelijke naam zonder de zichtbare tekst (WCAG 2.5.3), nu "Toon op kaart: Liander 91001"; (4) de popup na "Toon op kaart" kan door een filterwissel worden afgebroken en wordt nu afgevangen (preventief; de waargenomen AbortError bleek uit een ArcGIS-worker te komen).
- Niet uitgevoerd: live bronaanroepen, een echte telefoon (headless Edge op 390 px) en een schermlezer. axe vindt niet alle toegankelijkheidsproblemen.

**CI en release (features/i02-ci-demo).** De CI-workflow (.github/workflows/ci.yml) voert npm ci --ignore-scripts, typecheck, Vitest, build en npm audit uit, en npm run e2e op een eigen Windows-runner met de daar geïnstalleerde Edge. scripts/release.ps1 bouwt de frontend en neemt dist op in het releaseartifact; de API serveert die map daar via Frontend:DistPath. Zie [backend/README](../backend/README.md#releaseartifact-en-startprofiel). Op 10 december 2026 voerde de assistent op een andere pc dan eerder opnieuw uit: 71 Vitest-tests, typecheck, build, npm audit (0) en npm run e2e (13 van 13 geslaagd). De ontwikkelaar bevestigde de eerste groene run op GitHub.

**Bronvermelding (features/i03-documentatie).** De openbare pagina Bronnen en beperkingen (/over) noemt nu ook de bronvermelding met links: Liander (CC BY 4.0), Enexis via de provincie Groningen, Stedin met de disclaimer dat de gegevens geen KLIC-melding vervangen, OpenStreetMap-bijdragers en de ArcGIS Maps SDK. Gedekt door een uitgebreide componenttest (71 Vitest-tests) en door axe in de browsertests. Gebruikersuitleg staat in de [handleiding](../docs/handleiding.md).

**Demo (features/i04-demo).** Het [demodraaiboek](../docs/demo.md) loopt door de schermen: rollen, foutpad, opnieuw proberen, annuleren, export, kaart en inzichten. De assistent speelde het op 11 december 2026 na in headless Edge vanuit het artifact, op een datamap met echte Liander- en Enexis-gegevens, zonder paginafouten. De melding over ontbrekende Stedin-bestanden op het overzicht verwijst nu naar de map stedin in de datamap; de componenttest is daarop aangepast (71 Vitest-tests, e2e 13/13). Na de handmatige test door de ontwikkelaar is de opmaak van de feitenlijsten in kaarten verbeterd. Het langste label ("Gelezen / geaccepteerd / quarantaine") drukte de waarden in een smalle kolom, die midden in een woord afbraken. Nu is de labelkolom in een kaart hooguit 40% breed en breken woorden alleen als het moet. De assistent controleerde dat met screenshots op 1280, 1000 en 390 px, zonder horizontale scroll; npm run e2e slaagde 13/13 (axe en kleine schermen).

## Schermen

| Scherm | Gedrag |
| --- | --- |
| Overzicht | Laatste publicatie per bron, datakwaliteit, ontbrekende bronnen en bekende beperkingen |
| Jobs | Paginering, statusfilters, tijden, tellingen en detail met audit/quarantaine |
| Import starten | Admin kiest een toegestaan bronprofiel en ziet vaste selectie en mappingversie vóór starten |
| Jobdetail | Progress, verzoek tot annuleren, retry en exports met duidelijke statusregels |
| Kaart en inzichten | Bronlagen, bron-/spannings-/materiaalfilters, selectiegebied, popup met herleidbaarheid en kwaliteit |

Bij Running staat de UI niet gelijk aan een afgeronde publicatie. Bij annuleren wordt eerst het verzoek getoond; de eindstatus verschijnt pas nadat de backend die vastlegt. Retry is een nieuwe job, zichtbaar gekoppeld aan de vorige.

## Identity en API

De lokale demo gebruikt accounts met gehashte wachtwoorden, een HttpOnly-authcookie en CSRF-token voor mutaties. De server bepaalt Analyst/Admin; de UI gebruikt de rol alleen voor zichtbaarheid. Inloggegevens worden via setup aangemaakt, zonder standaardwachtwoord in Git. De frontend bewaart geen authgeheimen in localStorage. De API dwingt rechten en CSRF opnieuw af en retourneert veilige Problem Details. Gebouwd in features/i01-beveiliging; Entra staat alleen in het optionele Azure-plan.

De jobsschermen tonen uitsluitend jobs uit de API. Nepantwoorden bestaan alleen in de tests en worden niet als echte imports of opleverbewijs weergegeven.

## Kaart en presentatie

Gebouwd zoals hierboven beschreven (F05). Achtergrond van de keuze: eigen GeoJSON-lagen in WGS84 en bronattributie. De ArcGIS SDK ondersteunt een [OpenStreetMapLayer](https://developers.arcgis.com/javascript/latest/references/core/layers/OpenStreetMapLayer/). Een OSM-achtergrond is een keuze onder de voorwaarden van de tegelprovider, geen onbeperkte gratis tegelgarantie. Geen offline/bulk-tegeldownloads. Als een achtergrond niet beschikbaar is blijven eigen lagen en een foutmelding beschikbaar; betaalde ArcGIS-diensten worden niet stilzwijgend ingeschakeld.

Materialen en exacte spanningen die onbekend zijn worden als onbekend getoond. Verschillende brongebieden of spanningsklassen krijgen geen misleidende ranglijst.

**Geen KLIC en geen informatie voor graafveiligheid** blijft zichtbaar, ook op kleine schermen.

## Controles

Componenttests (Vitest, npm test) voor toegestane acties, null/lege resultaten en foutweergave tegen een nep-API. Browsertests (npm run e2e) tegen de echte API met lokale accounts: aanmelden, 401/403, CSRF, afmelden, verlopen sessie, imports, cancel/retry, kaart, inzichten, export, toegankelijkheid en kleine schermen; de bronnen zijn daarin vaste testantwoorden. Azure-aanmelding is geen vereiste.

Zie [frontend-TODO](TODO.md), [API-contract](../docs/api-contract.md) en [afrondingsplan](../docs/afrondingsplan.md).

## Technische bronnen

[React met een buildtool](https://react.dev/learn/build-a-react-app-from-scratch) en [Vite](https://vite.dev/guide/) ondersteunen de gekozen clientopzet naast de bestaande API. Voor OSM-tegels geldt de [tegelgebruiksrichtlijn](https://operations.osmfoundation.org/policies/tiles/): juiste HTTPS-URL, zichtbare attributie, browserreferer, normale caching en geen bulk/offline-download. De tegelachtergrond is vervangbaar en best-effort.
