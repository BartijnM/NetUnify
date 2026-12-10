# Frontend NetUnify

## Status en bouwkeuze — 10 december 2026

De ontwikkelaar heeft ook de frontend aan deze werkstroom toegewezen. Er is nog geen frontendimplementatie; dit document beschrijft het bouwontwerp.

React + TypeScript + Vite vormen de frontend. ArcGIS Maps SDK for JavaScript verzorgt kaartweergave van de NetUnify-GeoJSON-API. Exacte versies en de pakketlock worden bij implementatie vastgelegd. Node 24.21.0 en npm 12.2.2 zijn op deze laptop aangetroffen.

De productiebouw wordt door ASP.NET Core vanaf dezelfde origin geserveerd. Tijdens ontwikkeling gebruikt Vite een expliciete API-proxy; er komt geen brede wildcard-CORS-configuratie.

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

De lokale demo gebruikt accounts met gehashte wachtwoorden, een HttpOnly-authcookie en CSRF-token voor mutaties. De server bepaalt Analyst/Admin; de UI gebruikt de rol alleen voor zichtbaarheid. Inloggegevens worden via setup aangemaakt, zonder standaardwachtwoord in Git. De frontend bewaart geen authgeheimen in localStorage. De API dwingt rechten en CSRF opnieuw af en retourneert veilige Problem Details. Dit wordt in de beveiligingsbranch gebouwd; Entra staat alleen in het optionele Azure-plan.

De huidige fictieve jobs zijn alleen bruikbaar als expliciet herkenbare ontwikkelfixture. Ze worden niet als echte imports of opleverbewijs weergegeven.

## Kaart en presentatie

Gebruik de eigen GeoJSON-lagen in WGS84 en bronattributie. De ArcGIS SDK ondersteunt een [OpenStreetMapLayer](https://developers.arcgis.com/javascript/latest/references/core/layers/OpenStreetMapLayer/). Een OSM-achtergrond is een keuze onder de voorwaarden van de tegelprovider, geen onbeperkte gratis tegelgarantie. Geen offline/bulk-tegeldownloads. Als een achtergrond niet beschikbaar is blijven eigen lagen en een foutmelding beschikbaar; betaalde ArcGIS-diensten worden niet stilzwijgend ingeschakeld.

Materialen en exacte spanningen die onbekend zijn worden als onbekend getoond. Verschillende brongebieden of spanningsklassen krijgen geen misleidende ranglijst.

**Geen KLIC en geen informatie voor graafveiligheid** blijft zichtbaar, ook op kleine schermen.

## Controles

Componenttests voor toegestane acties, null/lege resultaten en foutweergave. Browsertests voor aanmelden met testidentity, jobs, cancel/retry, kaartselectie en export. Aanmelden met echte lokale accounts, 401/403, CSRF, uitloggen en het lokale releaseprofiel worden apart gecontroleerd. Azure-aanmelding is geen vereiste.

Zie [frontend-TODO](TODO.md), [API-contract](../docs/api-contract.md) en [afrondingsplan](../docs/afrondingsplan.md).

## Technische bronnen

[React met een buildtool](https://react.dev/learn/build-a-react-app-from-scratch) en [Vite](https://vite.dev/guide/) ondersteunen de gekozen clientopzet naast de bestaande API. Voor OSM-tegels geldt de [tegelgebruiksrichtlijn](https://operations.osmfoundation.org/policies/tiles/): juiste HTTPS-URL, zichtbare attributie, browserreferer, normale caching en geen bulk/offline-download. De tegelachtergrond is vervangbaar en best-effort.
