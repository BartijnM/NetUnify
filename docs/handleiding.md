# Handleiding lokale demo

Deze handleiding is voor iemand die NetUnify voor het eerst lokaal wil starten, gebruiken en beheren. Wil je de app aan anderen laten zien, gebruik dan het [demodraaiboek](demo.md). Ontwerp en bouwbewijs staan in de [technische opzet](technische-opzet.md), het [API-contract](api-contract.md) en [backend/README](../backend/README.md).

**Open liggingsdata voor analyse en demonstratie. Geen KLIC en geen informatie voor graafveiligheid.** Voor graafwerkzaamheden is altijd een KLIC-melding nodig.

## Wat je krijgt

NetUnify haalt een kleine, vaste selectie elektriciteitskabels op bij drie netbeheerders, zet die om naar één assetmodel en toont het resultaat in een webapp: jobs met tellingen, quarantaine en audit, een kaart met filters, kwaliteitsinzichten en GeoJSON-/CSV-exports. Eén proces levert frontend, API en achtergrondverwerking op dezelfde origin. Gegevens staan in een lokale SQLite-database. Er zijn twee rollen: **Analyst** leest, **Admin** mag daarnaast imports starten, annuleren en herhalen.

## Vereisten

| Wat | Waarvoor |
| --- | --- |
| Windows 10/11 met Windows PowerShell 5.1 (of PowerShell 7) | Start- en beheerscripts |
| ASP.NET Core Runtime 10 | Draaien van het releaseartifact (controle: dotnet --list-runtimes toont Microsoft.AspNetCore.App 10.x) |
| .NET SDK 10.0.400 en Node.js 24 | Alleen om het artifact zelf te bouwen of voor ontwikkelen; de SDK bevat ook de runtime |
| Microsoft Edge of Google Chrome (recent) | De webapp; de kaart gebruikt WebGL en WebAssembly |
| HTTPS-certificaat voor localhost | Buiten Development zijn de cookies altijd Secure. Eenvoudigst: dotnet dev-certs https --trust (vereist de SDK; bevestig de Windows-melding) |
| Internet | Liander- en Enexis-imports vragen live gegevens op; de kaartachtergrond komt van OpenStreetMap |
| Stedin-bestanden (optioneel) | Vijf bestanden uit de [Stedin-download](https://www.stedin.net/zakelijk/open-data/liggingsdata-kabels-en-leidingen) Middenspanningsverbindingen: .shp, .shx, .dbf, .prj en .cpg (samen circa 806 MB, uitgepakt) |

## Snel starten vanuit het releaseartifact

### 1. Artifact verkrijgen

Kies één van beide:

- **Zelf bouwen** vanuit een checkout, met SDK en Node:

  ~~~powershell
  cd C:\pad\naar\NetUnify
  powershell -ExecutionPolicy Bypass -File scripts\release.ps1
  ~~~

  Het resultaat staat in artifacts\netunify-0.1.0 (en als zip ernaast).

- **Downloaden uit CI**: open op GitHub de geslaagde run van de workflow CI, onderdeel Artifacts, en download netunify-release. Dat is een zip met daarin netunify-0.1.0.zip, het .sha256-bestand en het manifest. Controleer de hash en pak de binnenste zip uit:

  ~~~powershell
  (Get-FileHash .\netunify-0.1.0.zip -Algorithm SHA256).Hash.ToLower()
  Get-Content .\netunify-0.1.0.zip.sha256
  Expand-Archive .\netunify-0.1.0.zip -DestinationPath C:\NetUnify
  ~~~

### 2. Datamap kiezen

Kies een eigen map **buiten** de releasemap, bijvoorbeeld C:\NetUnifyData. Daar komen database, sleutelring en eventueel de Stedin-bestanden. Wil je Stedin gebruiken, zet de vijf bestanden dan in C:\NetUnifyData\stedin\ of geef bij iedere start -StedinShapefile met het pad naar het .shp-bestand op. Zonder die bestanden werkt alles, behalve de Stedin-import (de UI toont die bron dan als niet beschikbaar).

### 3. Database aanmaken, accounts maken en starten

Open PowerShell in de releasemap:

~~~powershell
cd C:\NetUnify\netunify-0.1.0
Set-ExecutionPolicy -Scope Process Bypass
$data = 'C:\NetUnifyData'

.\netunify.ps1 migrate -DataDir $data
.\netunify.ps1 account -DataDir $data -AccountAction create -User beheerder -Role Admin
.\netunify.ps1 account -DataDir $data -AccountAction create -User analist -Role Analyst
.\netunify.ps1 start -DataDir $data
~~~

- migrate maakt de database aan. De app migreert nooit zelf; zonder migrate weigert start.
- Bij create wordt het wachtwoord twee keer verborgen gevraagd: 12–128 tekens, minstens vijf verschillende tekens, zonder de gebruikersnaam. Er bestaat **geen standaardaccount of standaardwachtwoord**. Bewaar de wachtwoorden zelf, bijvoorbeeld in een wachtwoordmanager.
- start draait tot je **Ctrl+C** drukt. Laat het venster open.

### 4. Aanmelden

Open **https://localhost:7443** in Edge of Chrome en meld aan met een van de accounts. Een sessie geldt 30 minuten, daarna vraagt de app opnieuw om aan te melden.

## De demo gebruiken

| Scherm | Wat je ziet en doet |
| --- | --- |
| Overzicht | Per bron de laatste publicatie en datakwaliteit, ontbrekende bronnen en bekende beperkingen |
| Jobs | Alle imports met status, tijden en tellingen; filteren op bron en status. Admin ziet hier Import starten: kies een bronprofiel, bekijk de vaste selectie en mappingversie en klik Import starten |
| Jobdetail | Voortgang (de pagina ververst zelf), tellingen gelezen/geaccepteerd/quarantaine, quarantaineregels met reden, auditlog en de exports Download GeoJSON en Download CSV. Admin kan een lopende import annuleren (Import annuleren, daarna bevestigen) of een mislukte/geannuleerde import herhalen (Opnieuw proberen (nieuwe poging)) |
| Kaart en inzichten | De gepubliceerde assets van de drie bronnen op een OpenStreetMap-achtergrond, filters op bron, spanningsklasse en materiaal, Gebruik huidige kaartuitsnede voor een gebied, popups, een tabel met Toon op kaart, kwaliteitsinzichten en per bronversie een GeoJSON-export. Admin ziet hier ook Importeer dit gebied (zie hieronder) |
| Bronnen en beperkingen | Bronvermelding en de grenzen van de demo |

Goed om te weten:

- Een import vanaf de pagina Jobs haalt de **vaste selectie** van dat bronprofiel op: Liander laagspanning en Enexis middenspanning binnen een klein vast gebied, Stedin de eerste drie actieve middenspanningsrecords. Niet heel Nederland.
- **Eigen gebied importeren (Admin):** open Kaart en inzichten en zoom in op het gebied. Het paneel Importeer dit gebied toont de geschatte oppervlakte van de uitsnede. Klik Importeer Liander, Importeer Enexis of Importeer Stedin; je komt op de jobdetailpagina. De grens is 25 km² en 5000 lijnen per import. Is de uitsnede te groot, dan blijven de knoppen uit. Bevat het gebied meer dan 5000 lijnen, dan mislukt de import met een melding en wordt niets gepubliceerd. In een stad is dat vaak al bij enkele km² het geval: zoom dan verder in. Liander dekt vooral Gelderland, Noord-Holland, Flevoland en Friesland, Enexis (via de provincie Groningen) alleen de provincie Groningen en Stedin onder meer Utrecht en Rotterdam. Buiten het gebied van een bron levert een import 0 lijnen op. Per bron blijft één gebied gepubliceerd naast de vaste selectie: een nieuw gebied vervangt het vorige. Overlappen de vaste selectie en het gebied, dan meldt de pagina dat lijnen dubbel kunnen meetellen.
- Er draait één import tegelijk; maximaal tien wachten in de rij. Een import duurt hooguit 120 seconden, met 30 seconden per bronaanroep.
- Een mislukte of geannuleerde import verandert de vorige publicatie niet. Opnieuw proberen maakt een nieuwe poging, gekoppeld aan de vorige; die kan andere live gegevens opleveren.
- De Stedin-import leest alle vijf bestanden om de exacte bestandsversie vast te leggen. Dat duurt even.

## Beheer

### Accounts

Alle acties gebruiken dezelfde -DataDir en mogen ook terwijl de app draait.

| Opdracht | Effect |
| --- | --- |
| .\netunify.ps1 account -DataDir $data -AccountAction list | Naam, rol, status en eventuele blokkade (nooit wachtwoorden of hashes) |
| … -AccountAction create -User naam -Role Analyst | Nieuw account (Role: Analyst of Admin) |
| … -AccountAction set-password -User naam | Nieuw wachtwoord; heft een blokkade op en beëindigt bestaande sessies |
| … -AccountAction set-role -User naam -Role Admin | Andere rol; beëindigt bestaande sessies |
| … -AccountAction disable -User naam / enable | Uit- of inschakelen; uitschakelen beëindigt sessies |
| … -AccountAction unlock -User naam | Heft de blokkade na vijf mislukte aanmeldpogingen op (anders na 15 minuten vanzelf) |

Een wachtwoord geef je nooit als argument mee; het script weigert dat. Vanuit een wachtwoordmanager kan het via een pipe in dezelfde PowerShell-sessie, bijvoorbeeld $wachtwoord | .\netunify.ps1 account -DataDir $data -AccountAction set-password -User analist.

### Starten, stoppen en herstarten

- Stoppen: Ctrl+C in het startvenster. Herstarten: opnieuw .\netunify.ps1 start -DataDir $data.
- Jobs, publicaties, accounts en de sleutelring blijven bewaard; ook aangemelde sessies blijven geldig. Een import die door een stop werd onderbroken eindigt als mislukt met WORKER_INTERRUPTED en kan worden herhaald.
- Een andere poort: -Port 8443. Controle zonder te starten: .\netunify.ps1 check -DataDir $data (toont aantallen en openstaande migraties).

### Back-up en terugzetten

Stop de app en kopieer de hele datamap, inclusief keys\:

~~~powershell
Copy-Item -Recurse C:\NetUnifyData "C:\NetUnifyBackup\$(Get-Date -Format yyyyMMdd-HHmm)"
~~~

Terugzetten: app stoppen, datamap vervangen door de kopie, starten. Een database zonder bijbehorende keys\ werkt ook, maar dan zijn alle sessies en open paginacursors ongeldig en moet iedereen opnieuw aanmelden. Verwijder of vervang keys\ dus niet zomaar. De sleutels staan onversleuteld in die map; bescherm de datamap met normale bestandsrechten.

### Nieuwe versie installeren

1. Stop de app en maak een back-up van de datamap.
2. Pak de nieuwe release uit in een eigen map.
3. Voer daar .\netunify.ps1 migrate -DataDir $data uit en daarna start.

### Configuratie

netunify.ps1 zet zelf: ASPNETCORE_ENVIRONMENT=Production, Storage:Provider=Sqlite, Storage:ConnectionString (datamap\netunify.db), Api:KeyRingPath (datamap\keys), Frontend:DistPath (frontend\ in de release) en Worker:StedinShapefilePath. Andere instellingen kun je vóór het starten als omgevingsvariabele in dezelfde PowerShell-sessie zetten (dubbele underscore tussen sectie en naam); ze gelden tot je die sessie sluit:

| Instelling | Standaard | Betekenis |
| --- | --- | --- |
| Worker__SourceHttpTimeoutSeconds | 30 | Maximale wachttijd per bronaanroep (0,05–120) |
| Worker__AttemptTimeoutSeconds | 120 | Maximale duur van één import (0,05–600) |
| Worker__Enabled | true | false laat nieuwe imports wachten (alleen voor diagnose) |
| Storage__QueueCapacity | 10 | Maximaal aantal wachtende imports (1–100) |
| Auth__MaxFailedAttempts | 5 | Mislukte aanmeldpogingen vóór blokkade |
| Auth__LockoutMinutes | 15 | Duur van de blokkade |
| Auth__LoginAttemptsPerMinute | 10 | Aanmeldverzoeken per minuut per IP-adres |
| Kestrel__Certificates__Default__Path en __Password | – | Eigen .pfx-certificaat in plaats van het ontwikkelcertificaat |

Voorbeeld: $env:Worker__SourceHttpTimeoutSeconds = '60' en daarna start. Ongeldige waarden laten de app bij het starten stoppen met een melding. Een eigen certificaat hoort, net als de datamap, nooit in Git of in de releasemap.

## API

De webapp gebruikt dezelfde API die je ook zelf kunt aanroepen onder https://localhost:7443/api/v1. Volledig contract: [API-contract](api-contract.md). Kort:

- Aanmelden met een cookie: eerst GET /api/v1/auth/csrf voor een token, daarna POST /api/v1/auth/login met dat token in de header X-CSRF-TOKEN. Iedere wijzigende aanvraag (import starten, annuleren, herhalen, afmelden) vraagt opnieuw een geldig X-CSRF-TOKEN; starten en herhalen ook een Idempotency-Key.
- Lezen (Analyst en Admin): GET /sources, /jobs, /jobs/{id}, /jobs/{id}/errors, /jobs/{id}/audit, /jobs/{id}/exports/assets (GeoJSON), /jobs/{id}/exports/errors (CSV), /assets en /insights.
- Wijzigen (Admin): POST /jobs met {"sourceProfile": "stedin-mv-sample"} (of liander-lv-sample, enexis-mv-sample), POST /jobs/{id}/cancel en POST /jobs/{id}/retry.
- Zonder sessie 401, onvoldoende rechten 403, fouten als application/problem+json met een code. /health/live en /health/ready zijn openbaar.

Voorbeeld in Windows PowerShell 5.1 (het wachtwoord wordt verborgen gevraagd):

~~~powershell
$base = 'https://localhost:7443/api/v1'
$web = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$csrf = (Invoke-RestMethod "$base/auth/csrf" -WebSession $web).token
$pw = Read-Host 'Wachtwoord' -AsSecureString
$body = @{ userName = 'analist'; password = [System.Net.NetworkCredential]::new('', $pw).Password } | ConvertTo-Json
Invoke-RestMethod "$base/auth/login" -Method Post -WebSession $web -ContentType 'application/json' -Headers @{ 'X-CSRF-TOKEN' = $csrf } -Body $body
(Invoke-RestMethod "$base/jobs" -WebSession $web).items | Format-Table operator, status, submittedAt
~~~

## Bronnen en bronvermelding

| Bron | Gegevens in NetUnify | Herkomst en voorwaarden |
| --- | --- | --- |
| Liander | Laagspanningskabel (laag 112), vaste RD-bbox 210650,467800–210850,468000, live opgevraagd | [Liander open data](https://www.liander.nl/over-ons/open-data), ArcGIS-laag Liander Open Data Elektra. Het ArcGIS-item vermeldt **CC BY 4.0** (geraadpleegd 17 november 2026): vermeld Liander als bron |
| Enexis | Middenspanningskabel via de provincie Groningen (laag 2), vaste RD-bbox 252500,608250–252700,608450, live opgevraagd | [Laag](https://geoservices.provinciegroningen.nl/server/rest/services/BasisdataExtern/EnergieEnexis/MapServer/2) en [gebruiksvoorwaarden](https://geoservices.provinciegroningen.nl/server/rest/services/BasisdataExtern/EnergieEnexis/MapServer/2/iteminfo) van de provincie Groningen; daar stonden bij raadplegen (17 november 2026) geen gebruiksbeperkingen. Vermeld Enexis en de provincie Groningen als bron |
| Stedin | Middenspanningsverbindingen, eerste drie actieve records uit lokaal geplaatste bestanden | [Stedin liggingsdata](https://www.stedin.net/zakelijk/open-data/liggingsdata-kabels-en-leidingen) met disclaimer: de liggingsdata vervangen geen KLIC-melding. De voorwaarden voor herpublicatie via NetUnify zijn niet bevestigd; de bestanden blijven privé |
| Kaartachtergrond | Tegels van tile.openstreetmap.org | © [OpenStreetMap-bijdragers](https://www.openstreetmap.org/copyright), volgens de [tegelgebruiksrichtlijn](https://operations.osmfoundation.org/policies/tiles/): geen bulk- of offline-download, beschikbaarheid niet gegarandeerd |
| Kaartcomponent | ArcGIS Maps SDK for JavaScript 5.2.13, zelf gehost in de release | Esri; de SDK haalt in NetUnify geen gegevens of diensten bij Esri op |

De app toont de bronvermelding in de broncatalogus, op het overzicht en op de pagina Bronnen en beperkingen. Bronfeiten, mappings en open bronvragen staan in het [datasheet](../backend/docs/datasheet.md).

## Beperkingen

- **Geen KLIC, geen graafveiligheid**, geen volledige of actuele netinformatie.
- Kleine vaste selecties en gebieden tot 25 km² en 5000 lijnen: geen landelijke dekking. Laagspanning (Liander) en middenspanning (Enexis, Stedin) in verschillende gebieden zijn niet onderling vergelijkbaar; de app maakt daarom geen ranglijst.
- Peildata van de bronnen zijn onbekend; NetUnify legt alleen het ophaalmoment vast. Bron-ID's zijn niet aantoonbaar stabiel tussen publicaties.
- Live bronnen kunnen traag of onbereikbaar zijn. Op 10 december 2026 antwoordde de Enexis-dienst van de provincie Groningen tijdens een test niet binnen 120 seconden, ook niet op een metadata-aanvraag; de import eindigde zoals bedoeld als mislukt met SOURCE_HTTP_ERROR en de vorige publicatie bleef staan.
- Een herhaalde import kan andere gegevens opleveren dan de vorige; bitidentieke herhaling is niet beloofd.
- De omrekening van RD naar WGS84 voor kaart en export is een benadering (geen volledige RDNAPTRANS); geschikt voor weergave, niet voor maatvoering.
- Eén lokale gebruiker-installatie: één proces, één import tegelijk, SQLite. Geen e-mail, wachtwoordherstel of zelfregistratie; accounts beheer je met netunify.ps1.
- Het startscript is voor Windows. De gepubliceerde app zelf is framework-dependent en kan elders met dezelfde omgevingsvariabelen draaien, maar dat is niet getest.
- Toegankelijkheid is met automatische controles (axe, WCAG 2.1 A/AA) en op smalle schermen getest, niet met een schermlezer of een echte telefoon.
- Azure is geen onderdeel van de demo; zie het [optionele Azure-plan](azure-deployment.md).

## Problemen oplossen

| Melding of gedrag | Oorzaak en oplossing |
| --- | --- |
| Het script mag niet worden uitgevoerd (execution policy) | Set-ExecutionPolicy -Scope Process Bypass in hetzelfde venster |
| De ASP.NET Core Runtime 10 is niet gevonden | Runtime 10 installeren (of de .NET SDK 10) |
| Kies een DataDir buiten het artifact | Gebruik een map buiten de releasemap |
| Start stopt met Apply storage migrations … before starting the worker | Eerst .\netunify.ps1 migrate -DataDir … |
| Start stopt met een certificaatfout, of de browser meldt een onveilige verbinding | dotnet dev-certs https --trust uitvoeren en bevestigen, of een eigen certificaat instellen (zie Configuratie) |
| Start stopt omdat de poort in gebruik is | Andere poort met -Port, of het andere proces stoppen |
| Aanmelden lukt niet | Controleer naam en wachtwoord. Na vijf mislukte pogingen is het account 15 minuten geblokkeerd (unlock heft dat op); te veel pogingen per minuut geeft een wachtmelding. Bij twijfel set-password |
| Na enige tijd opnieuw aanmelden | Normaal: een sessie duurt 30 minuten |
| Job mislukt met SOURCE_HTTP_ERROR | De bron was onbereikbaar of antwoordde niet binnen 30 seconden. Later opnieuw proberen; zie Beperkingen |
| Job mislukt met JOB_TIMEOUT | De import duurde langer dan 120 seconden. Later opnieuw proberen |
| Job mislukt met WORKER_INTERRUPTED | De app werd tijdens de import gestopt. Opnieuw proberen |
| Stedin niet beschikbaar of SOURCE_FILES_MISSING | Niet alle vijf bestanden staan in datamap\stedin\ (of op het pad van -StedinShapefile) |
| Melding dat de wachtrij vol is | Er wachten al tien imports; even wachten |
| Kaart zonder achtergrond | OpenStreetMap is niet bereikbaar; de eigen lagen, tabel en inzichten blijven werken |
| Ongeldige cursor bij Meer laden | Een paginacursor is 30 minuten geldig of de sleutelring is vervangen; lijst opnieuw laden |

Foutmeldingen in de app tonen een traceId. De app schrijft zijn logregels in het startvenster; daar staan geen wachtwoorden of bronantwoorden in.

## Voor ontwikkelaars

Ontwikkelmodus zonder artifact (Development, HTTP op http://localhost:5216, database data\netunify.db in de repo, buiten Git): zie [backend/README](../backend/README.md#lokaal-starten-en-testen) en [frontend/README](../frontend/README.md). Controles: dotnet test (backend), npm test, npm run typecheck en npm run e2e in frontend\. CI draait dezelfde controles plus het bouwen en rooktesten van het artifact (.github/workflows/ci.yml). In Development bestaan extra proefroutes onder /dev; POST /dev/jobs/sample start een echte Liander-import.
