# Frontend-TODO

De frontend valt sinds 10 december 2026 onder dezelfde afrondingsopdracht als de backend. Alleen gebouwd en gecontroleerd gedrag wordt afgevinkt.

- [x] F01. Maak React/TypeScript/Vite-basis met navigatie, responsive layout, herbruikbare API-client en zichtbare casusgrens. Bouw en typecheck moeten slagen. Gebouwd op features/frontend-basis; de assistent controleerde 20 geslaagde Vitest-tests, typecheck/build, npm audit (0), een rooktest achter de Vite-proxy met echte API en tijdelijke database, en screenshots op 1280/600 px. Zie [README](README.md).
- [ ] F02. Voeg lokaal aanmelden met authcookie, CSRF, sessiestatus en rolafhankelijke acties toe. Controleer uitloggen, ontbrekende rechten en verlopen sessie; serverautorisatie blijft leidend.
- [ ] F03. Bouw gepagineerde jobs en jobdetail met echte gegevens, progress, tijden, tellingen en audit. Test lege lijst, voorlopige tellingen, bronfouten en paginering.
- [ ] F04. Bouw starten, annuleren en retry met serverregels, bevestigde bronselectie en idempotencykeys. Controleer 401/403/409/429 en dubbel klikken.
- [ ] F05. Bouw ArcGIS-kaart met drie bronlagen, GeoJSON, filters, bronmetadata en popups. Controleer nul features, meerdere gebieden, ontbrekende achtergrond en alle pagina's binnen de gestelde grens.
- [ ] F06. Toon kwaliteitsmaten, materiaal-/spanningsmix en gebiedsgebonden dichtheid. Controleer null, noemer nul, niet-gemeten waarden en verschillende selecties.
- [ ] F07. Bouw GeoJSON-/CSV-export, downloadfouten en geblokkeerde acties voor onbruikbare resultaten.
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

De technische bouwbasis staat in [README](README.md). De volledige volgorde staat in het [afrondingsplan](../docs/afrondingsplan.md). De frontendbasis is gebouwd (F01). Er zijn nog geen jobs-, kaart- of exportschermen, geen productie-aanmelding en geen browsertests met echte lokale accounts.
