# Frontend-TODO

De frontend valt sinds 10 december 2026 onder dezelfde afrondingsopdracht als de backend. Alleen gebouwd en gecontroleerd gedrag wordt afgevinkt.

- [x] F01. Maak React/TypeScript/Vite-basis met navigatie, responsive layout, herbruikbare API-client en zichtbare casusgrens. Bouw en typecheck moeten slagen. Gebouwd op features/frontend-basis; de assistent controleerde 20 geslaagde Vitest-tests, typecheck/build, npm audit (0), een rooktest achter de Vite-proxy met echte API en tijdelijke database, en screenshots op 1280/600 px. Zie [README](README.md).
- [x] F02. Voeg lokaal aanmelden met authcookie, CSRF, sessiestatus en rolafhankelijke acties toe. Controleer uitloggen, ontbrekende rechten en verlopen sessie; serverautorisatie blijft leidend. Gebouwd op features/i01-beveiliging; de assistent controleerde met componenttests in StrictMode (aanmelden met CSRF, algemene foutmelding, 429, dubbel klikken, afmelden met nieuw token, al verlopen sessie, server onbereikbaar, 401 midden in gebruik) en met een echte rooktest: API met tijdelijke database, accounts via de beheeropdracht, headless Edge (Analyst zonder en Admin met importknop, HttpOnly-cookie, logout zonder CSRF 400). Zie [README](README.md#aanmelden-featuresi01-beveiliging-f02).
- [x] F03. Bouw gepagineerde jobs en jobdetail met echte gegevens, progress, tijden, tellingen en audit. Test lege lijst, voorlopige tellingen, bronfouten en paginering. Gebouwd op features/frontend-jobs; de assistent controleerde met componenttests tegen nep-API-antwoorden: lege lijst, filters met cursorreset, Meer laden, INVALID_CURSOR, 401, polling tot eindstatus (lijst en detail), voorlopige tellingen, bronfout, quarantaine- en auditpaginering en onbekende job. Browserflow met echte jobs volgt in F08 na I01.
- [x] F04. Bouw starten, annuleren en retry met serverregels, bevestigde bronselectie en idempotencykeys. Controleer 401/403/409/429 en dubbel klikken. Gebouwd op features/frontend-jobs; gecontroleerd met componenttests: onbeschikbaar profiel uitgeschakeld, selectie zichtbaar vóór starten, één POST bij dubbel klikken, Idempotency-Key en CSRF, dezelfde sleutel na netwerkfout (start en retry), 401, 403, 429, CANCEL_TOO_LATE (409), annuleren met bevestiging, lopend annuleringsverzoek en geen acties voor Analyst. Niet tegen een echte bron uitgevoerd.
- [x] F05. Bouw ArcGIS-kaart met drie bronlagen, GeoJSON, filters, bronmetadata en popups. Controleer nul features, meerdere gebieden, ontbrekende achtergrond en alle pagina's binnen de gestelde grens. Gebouwd op features/frontend-kaart-inzichten (ArcGIS Maps SDK 5.2.13, assets zelf gehost). Gecontroleerd met componenttests tegen nep-API-antwoorden en een nepkaart (paginering via Link-header, paginagrens, filters, gebied, nul features, onbereikbare achtergrond, kaart die niet laadt, publicatiewissel, historische poging, 401/409) en met een tijdelijke harness in headless Edge: echte ArcGIS-rendering van lijnen, overzichtsmarkers, popup, OSM-achtergrond, 1280/600 px en geen verzoeken naar Esri-servers. Browserflow met echte API volgt in F08 na I01.
- [x] F06. Toon kwaliteitsmaten, materiaal-/spanningsmix en gebiedsgebonden dichtheid. Controleer null, noemer nul, niet-gemeten waarden en verschillende selecties. Gebouwd op features/frontend-kaart-inzichten; gecontroleerd met componenttests: mix met onbekend, null met reden (niet gemeten, noemer nul, gebied buiten bronselectie, meerdere bronnen), materiaalfilter, geen publicatie en de melding dat importkwaliteit de volledige import betreft.
- [x] F07. Bouw GeoJSON-/CSV-export, downloadfouten en geblokkeerde acties voor onbruikbare resultaten. Gebouwd op features/frontend-export (jobdetail en per bronversie op de kaart). Gecontroleerd met componenttests tegen nep-API-antwoorden (geslaagd/lopend/mislukt, 401, 409, netwerkfout, verkeerd type, dubbel klikken, veilige bestandsnaam) en met een tijdelijke harness in headless Edge waarin beide bestanden echt werden opgeslagen met servernaam en juiste inhoud. Niet tegen de echte API gedownload (vereist I01).
- [ ] F08. Controleer integratie met echte backend, toegankelijkheid, kleine schermen, loading/error/empty states en browserflows.
- [ ] F09. Controleer releasebuild, same-origin hosting en lokale demonstratie met eigen demoaccounts. Azure is uitsluitend een optioneel plan.

## Branchverdeling

| Branch | Taken |
| --- | --- |
| features/frontend-basis | F01 en lokale testidentity-adapter, geen productie-authbypass |
| features/frontend-jobs | F03 en F04 |
| features/frontend-kaart-inzichten | F05 en F06 |
| features/frontend-export | F07 en visuele afwerking |
| features/i01-beveiliging | F02, lokale accounts, cookies, CSRF en rollen |
| features/b01-integratie | F08 |
| features/i02-ci-demo / features/i03-documentatie / features/i04-demo | F09 en opleverbewijs |

De technische bouwbasis staat in [README](README.md). De volledige volgorde staat in het [afrondingsplan](../docs/afrondingsplan.md). De frontendbasis (F01), aanmelden (F02), de jobsschermen (F03, F04), kaart en inzichten (F05, F06) en exports (F07) zijn gebouwd. Aanmelden is met echte lokale accounts in een browser gecontroleerd; de volledige integratie met echte imports volgt in F08.
