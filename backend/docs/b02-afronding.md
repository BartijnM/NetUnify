# B02 — Afronding lokale Liander-proef

Op 4 december 2026 is de huidige code naar een geïsoleerde kopie overgenomen. De door de ontwikkelaar toegevoegde test TruncatedResponseIsRejected is aanwezig. Daarbovenop bevat LianderConnectorFailureTests zeven gevallen: HTTP-fout, ArcGIS-fout met HTTP 200, drie ongeldige features-waarden, geldige lege selectie en annulering. Er zijn geen nieuwe afhankelijkheden of productiecodewijzigingen nodig voor dit pakket.

De volledige suite is in de geïsoleerde kopie uitgevoerd: **42 geslaagd, 0 mislukt, 0 overgeslagen**. Na een geslaagde online restore zijn geen restorewaarschuwingen meer gemeld. De bestaande connector weigert een afgekapt antwoord; paginering is niet toegevoegd.

B02 was al afgevinkt voor de vaste Liander-selectie. Deze afronding versterkt de foutcontroles binnen die scope. Publieke assets, databaseopslag, duurzame jobs, paginering, volledige CRS-review en nauwkeurigheid buiten het ene referentiepunt blijven vervolgwerk. De bestaande live resultaten van 23 records zijn eerdere meetmomenten; de bronnen kunnen veranderen.

Voer na toepassing zelf uit vanuit de reporoot:

```powershell
dotnet test backend/NetUnify.Api.Tests/NetUnify.Api.Tests.csproj
```

Verwacht 42 geslaagde tests. Commitvoorstel: `Rond de lokale Liander-proef af met tests voor bronfouten, lege selecties en annulering.`

**Geen KLIC en geen informatie voor graafveiligheid.**
