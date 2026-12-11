# Demo: draaiboek en bewijs

Dit draaiboek is voor wie NetUnify in 5–8 minuten laat zien, bijvoorbeeld aan een docent of opdrachtgever. Het toont de afgesproken onderdelen in de echte app: drie bronnen, kwaliteit, een foutpad, annuleren en opnieuw proberen, export, mappingversie, rollen en een groene pipeline. Starten en beheer staan in de [handleiding](handleiding.md).

**Open liggingsdata voor analyse en demonstratie. Geen KLIC en geen informatie voor graafveiligheid.**

## Voorbereiden (een dag van tevoren, circa 15 minuten)

1. Bouw het artifact (of download het uit de laatste groene CI-run, zie de handleiding):

   ~~~powershell
   powershell -ExecutionPolicy Bypass -File scripts\release.ps1
   ~~~

2. Maak met het voorbereidingsscript een **nieuwe** demodatamap buiten de repository. Het script vraagt twee keer verborgen een wachtwoord voor beheerder en analist, en heeft de vijf Stedin-bestanden nodig:

   ~~~powershell
   powershell -ExecutionPolicy Bypass -File scripts\demo-voorbereiden.ps1 -ReleaseDir artifacts\netunify-0.1.0 -DataDir C:\NetUnifyDemo -StedinShapefile data\stedin\Middenspanningsverbindingen.shp
   ~~~

   Het script duurt ongeveer 20 seconden. Het doet het volgende:

   - **Database en accounts:** het maakt de database en de twee accounts aan.
   - **Foutpad:** het start de app eerst zonder Stedin-bestanden. Een Stedin-import mislukt dan echt met SOURCE_FILES_MISSING. Die job blijft staan voor de demo.
   - **Imports:** daarna start het de app met de bestanden, doet een Stedin-import, annuleert een tweede Stedin-import en doet live imports van Liander en Enexis.
   - **Controles:** rollen, exports, mappingversies en inzichten. Alle resultaten komen in een verslag in de datamap: demo-bewijs-*.md.

   Staat er onder Waarschuwingen dat Liander of Enexis niet antwoordde? Dan was die bron op dat moment traag of onbereikbaar. Kies dan een nieuwe map en probeer het later opnieuw, of gebruik in de demo de terugvaloptie hieronder.

3. Open vooraf in de browser:
   - het tabblad met de geslaagde CI-run op GitHub (Actions → CI);
   - het verslag demo-bewijs-*.md;
   - dit draaiboek.

## Vlak voor de demo (5 minuten)

~~~powershell
cd C:\pad\naar\NetUnify\artifacts\netunify-0.1.0
.\netunify.ps1 start -DataDir C:\NetUnifyDemo -StedinShapefile C:\pad\naar\NetUnify\data\stedin\Middenspanningsverbindingen.shp
~~~

Open daarna https://localhost:7443 en meld aan als **analist**. Zet de browser op 100 % zoom en sluit meldingen.

## Draaiboek

| Tijd | Scherm | Doen | Laten zien |
| --- | --- | --- | --- |
| 0:00 | Overzicht (analist) | Kort de casus noemen | Gele balk met de casusgrens, de drie bronnen met laatste publicatie en kwaliteit |
| 0:45 | Jobs (analist) | Open de mislukte Stedin-job | **Rollen:** de analist ziet alle jobs, maar geen Import starten en geen Opnieuw proberen. **Foutpad:** status Mislukt, de melding "De lokale bronbestanden ontbreken.", geen resultaat en een auditlog |
| 1:30 | Afmelden, aanmelden als beheerder | Open dezelfde mislukte job en klik **Opnieuw proberen (nieuwe poging)** | Een nieuwe job, gekoppeld aan de vorige poging, die binnen enkele seconden Geslaagd is. De bestanden zijn nu aanwezig. De mislukte poging blijft als geschiedenis staan |
| 2:30 | Jobs (beheerder) | Kies bij Import starten **Liander** | **Mappingversie:** de vaste selectie en "mapping liander-lv-v1" staan vóór het starten in beeld, met de waarschuwing dat het een echte bronaanroep is |
| 3:00 | Jobdetail | Klik **Import starten**, dan direct **Import annuleren** en **Bevestig annuleren** | **Annuleren:** de status wordt Geannuleerd, met "Geen beschikbaar resultaat". De auditlog toont het annuleringsverzoek. Een Liander-import duurt circa 5 seconden; lukt annuleren niet op tijd, open dan de voorbereide geannuleerde Stedin-job |
| 4:00 | Jobs | Open de geslaagde Liander- of Enexis-job | **Import:** tellingen gelezen, geaccepteerd en quarantaine, de mappingversie en de auditlog |
| 4:30 | Jobdetail | Klik **Download GeoJSON** en **Download CSV** | **Export:** de GeoJSON bevat evenveel lijnen als er geaccepteerd zijn, met herkomst en mappingversie per lijn. De CSV bevat de quarantaineregels, of alleen de kopregel als die er niet zijn |
| 5:00 | Kaart en inzichten | Zet bronlagen aan en uit, zoom per bron en filter op spanningsklasse | **Drie bronnen:** Liander, Enexis en Stedin op de kaart, met per bron dataset, selectie, mappingversie en ophaalmoment |
| 6:00 | Kaart en inzichten, Inzichten | Scroll naar Importkwaliteit | **Kwaliteit:** gelezen, geaccepteerd en quarantaine per bron, plus bekende spanning en bekend materiaal. Onbekend blijft onbekend, nooit nul. De app vergelijkt LS en MS niet als volledige netten |
| 6:45 | GitHub, Actions | Open de groene run | **Groene pipeline:** de jobs backend, frontend, e2e en release met rooktest, en het releaseartifact als download |
| 7:15 | Bronnen en beperkingen | Afsluiten | Bronvermelding en beperkingen: kleine vaste selecties, live bronnen kunnen uitvallen, geen KLIC |

Met vragen tussendoor kom je op ongeveer 8 minuten. Is er minder tijd, sla dan de stappen van 4:00 en 6:45 over.

## Als iets niet werkt

| Situatie | Terugvaloptie |
| --- | --- |
| Liander of Enexis antwoordt niet (SOURCE_HTTP_ERROR) | Dit is zelf een foutpad. Laat de mislukte job zien en vertel dat de vorige publicatie op de kaart blijft staan. Toon daarna de geslaagde import uit de voorbereiding |
| Annuleren was te laat (de import is al Geslaagd) | Open de voorbereide job Stedin geannuleerd: Geannuleerd, niets gepubliceerd en een auditlog met het annuleringsverzoek |
| Geen internet | De kaartachtergrond ontbreekt, maar lagen, tabel, inzichten, jobs en exports werken. Sla de live Liander-import over en gebruik de voorbereide jobs |
| Aanmelden lukt niet | Gebruik in een tweede PowerShell-venster .\netunify.ps1 account -DataDir C:\NetUnifyDemo -AccountAction set-password -User analist (of unlock) |
| De app start niet | Zie Problemen oplossen in de [handleiding](handleiding.md#problemen-oplossen) |

## Bewijs per onderdeel

| Onderdeel | In de demo | Automatisch (vaste testantwoorden) | Met echte bronnen |
| --- | --- | --- | --- |
| Drie bronnen | Kaart met drie lagen | e2e 2-importflow: Liander, Enexis en Stedin; backendtests per connector en mapper | demo-voorbereiden.ps1: Liander en Enexis live, Stedin uit lokale bestanden |
| Import | Jobdetail met tellingen | e2e 2-importflow; backendtests van worker, uitvoering en opslag | idem, met tellingen in het verslag |
| Kwaliteit | Importkwaliteit, quarantaine | e2e: Liander-import met een afgekeurd testrecord in quarantaine (gelezen 6, geaccepteerd 5, quarantaine 1) en kaart met inzichten; backend: AssetsInsightsApiTests | Kwaliteitstabel in het verslag. De live selecties hadden op 11 december 2026 geen quarantaine |
| Foutpad | Mislukte Stedin-job | e2e: Enexis-bronfout, daarna een geslaagde retry; backend: SourceImportExecutorTests en ImportWorkerTests (time-out, bronfout, SOURCE_FILES_MISSING) | Echte SOURCE_FILES_MISSING zonder Stedin-bestanden; Enexis-uitval op 10 december 2026 (zie de handleiding) |
| Annuleren en opnieuw proberen | Live annuleren en Opnieuw proberen | e2e: annuleren tijdens een lopende bronaanroep; backend: ImportWorkerTests en DurableImportJobRepositoryTests (annuleren tijdens uitvoering en in de wachtrij, retry) | Stedin geannuleerd tijdens het lezen; retry via de UI in de browsercontrole |
| Export | Download GeoJSON en CSV | e2e: beide exports; backendtests voor de exports | Aantal features en quarantaineregels per job tegen de tellingen |
| Mappingversie | Import starten, jobdetail, kaart | backend: MAPPING_VERSION_UNSUPPORTED in JobsApiTests en SourceImportExecutorTests | Broncatalogus, job en GeoJSON-metadata gelijk |
| Rollen | Analist zonder beheeracties | e2e 1-toegang: Analyst 403, CSRF; backendtests voor autorisatie | Analyst 403 op starten, annuleren en opnieuw proberen |
| Groene pipeline | GitHub Actions | .github/workflows/ci.yml | Run #1 op features/i02-ci-demo (commit 44fd030), bevestigd door de ontwikkelaar |

De automatische tests gebruiken vaste HTTP-antwoorden en tijdelijke shapefiles. Dat is geen live broncontrole. Alleen de laatste kolom gebruikt echte bronnen, met de datum van de controle.

## Generale repetitie op 11 december 2026

De assistent voerde op 11 december 2026 het voorbereidingsscript uit op deze pc. Daarbij gebruikte hij het artifact van bronrevisie 3efee72 (de backendcode is sindsdien niet gewijzigd), een tijdelijke datamap en eigen accounts met willekeurige wachtwoorden. Het script gaf 40 geslaagde controles en geen waarschuwingen, in 18 seconden:

| Job | Status | Gelezen / geaccepteerd / quarantaine | Mapping | Duur |
| --- | --- | --- | --- | --- |
| Stedin zonder bestanden | Mislukt, SOURCE_FILES_MISSING | – | stedin-mv-v1 | 0,0 s |
| Stedin met bestanden | Geslaagd | 3 / 3 / 0 | stedin-mv-v1 | 1,2 s |
| Stedin, tweede import | Geannuleerd tijdens het lezen; niets gepubliceerd | – | stedin-mv-v1 | 0,9 s |
| Liander live | Geslaagd | 23 / 23 / 0 | liander-lv-v1 | 4,6 s |
| Enexis live | Geslaagd | 18 / 18 / 0 | enexis-mv-v1 | 0,2 s |

Daarna speelde de assistent het draaiboek na in headless Edge op dezelfde datamap, gestart met netunify.ps1:

- **Analist:** ziet de mislukte job zonder beheeracties.
- **Beheerder:**
  - Opnieuw proberen gaf een geslaagde, gekoppelde nieuwe poging.
  - Een live Liander-import via de UI werd geannuleerd en eindigde als Geannuleerd.
  - De kaart toonde de drie bronnen.
  - Download GeoJSON (Enexis) leverde 18 features met mapping enexis-mv-v1.

Er waren geen paginafouten of CSP-meldingen. Een eerdere poging van het script die dag slaagde ook, met Enexis in 1,4 s. Op 10 december 2026 antwoordde Enexis niet. Die uitval is precies de reden voor de terugvaloptie.

Niet getest: annuleren met menselijke reactietijd. In de browsercontrole werd binnen 0,1 s geannuleerd. Een demo met een echt publiek is niet door de assistent gedaan.
