# NetUnify — lokale release

Deze map is een releaseartifact van NetUnify: de gepubliceerde API (app\), de gebouwde frontend (frontend\) en het beheer-/startscript netunify.ps1. De app draait in **Production** over **HTTPS** op één origin, met SQLite en lokale accounts. Bronbestanden, database en sleutels zitten er bewust niet in.

**Geen KLIC en geen informatie voor graafveiligheid.** Analyse en demonstratie van een beperkte selectie open data.

## Vereisten

- Windows met Windows PowerShell 5.1 of PowerShell 7.
- ASP.NET Core Runtime 10 (controle: dotnet --list-runtimes toont Microsoft.AspNetCore.App 10.x).
- Een HTTPS-certificaat voor localhost. Zonder eigen certificaat gebruikt de app het ASP.NET Core-ontwikkelcertificaat; dat maak en vertrouw je met dotnet dev-certs https --trust (daarvoor is de .NET SDK nodig).
- Een eigen datamap buiten deze releasemap, bijvoorbeeld D:\NetUnifyData. Voor Stedin horen daarin de vijf bestanden stedin\Middenspanningsverbindingen.shp, .shx, .dbf, .prj en .cpg (of geef -StedinShapefile op). Liander en Enexis worden bij een import live opgevraagd.

## Eerste keer

Vanuit deze map in PowerShell (zo nodig eerst Set-ExecutionPolicy -Scope Process Bypass):

~~~powershell
.\netunify.ps1 migrate -DataDir D:\NetUnifyData
.\netunify.ps1 check -DataDir D:\NetUnifyData
.\netunify.ps1 account -DataDir D:\NetUnifyData -AccountAction create -User beheerder -Role Admin
.\netunify.ps1 account -DataDir D:\NetUnifyData -AccountAction create -User analist -Role Analyst
.\netunify.ps1 start -DataDir D:\NetUnifyData
~~~

Open daarna https://localhost:7443 en meld aan. Er is geen standaardaccount en geen standaardwachtwoord; het wachtwoord wordt twee keer verborgen gevraagd (12–128 tekens, minstens vijf verschillende tekens, zonder de gebruikersnaam). Stop de app met Ctrl+C. Een andere poort: -Port 8443.

## Herstarten en bijwerken

- Opnieuw starten: alleen .\netunify.ps1 start met dezelfde -DataDir. Jobs, publicaties, accounts en sleutels blijven bewaard; een wachtende job gaat na de start verder en een onderbroken claim wordt hersteld.
- Nieuwe release: stop de app, pak de nieuwe release in een eigen map uit, voer daar migrate uit met dezelfde -DataDir en start. De app migreert nooit zelf; met openstaande migraties weigert ze te starten.
- Maak vóór migrate een kopie van de datamap als je terug wilt kunnen.
- Verwijder of vervang keys\ in de datamap niet zomaar: lopende sessies en paginacursors worden dan ongeldig.

## Accountbeheer

.\netunify.ps1 account -DataDir D:\NetUnifyData -AccountAction gevolgd door create of set-role (met -User en -Role), set-password, disable, enable of unlock (met -User), of list. Wachtwoorden worden nooit als argument meegegeven. Bij een pipe geldt de eerste regel van de invoer.

## Meer uitleg

De volledige handleiding (gebruik, configuratie, API, bronvermelding, beperkingen en problemen oplossen) staat in de repository in docs/handleiding.md. Een mislukte Liander- of Enexis-import met SOURCE_HTTP_ERROR betekent meestal dat de live bron niet of te traag antwoordde; probeer het later opnieuw. De vorige publicatie blijft staan.

## Inhoud en controle

release-manifest.json noemt versie, bronrevisie, SDK-/Node-versie en de SHA-256 van ieder bestand. Naast de zip staat een .sha256-bestand.
