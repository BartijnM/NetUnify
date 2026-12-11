import { Link } from 'react-router';
import { CASE_BOUNDARY } from '../components/Layout';

export function AboutPage() {
  return (
    <section aria-labelledby="about-title">
      <h1 id="about-title">Bronnen en beperkingen</h1>
      <p className="notice"><strong>{CASE_BOUNDARY}</strong></p>
      <ul className="plain-list">
        <li>Liander laagspanning: vaste RD-selectie van 200 × 200 m, maximaal 100 records.</li>
        <li>Enexis middenspanning (via provincie Groningen): vaste RD-selectie van 200 × 200 m, maximaal 100 records.</li>
        <li>Stedin middenspanning: de eerste drie actieve records uit een lokaal bestand, zonder gebied.</li>
        <li>Geen landelijke dekking. Selecties verschillen in gebied en spanningsniveau en worden niet als gelijkwaardige netten vergeleken.</li>
        <li>Onbekend materiaal en onbekende exacte spanning worden als onbekend getoond, nooit als nul.</li>
        <li>De kaart gebruikt een WGS84-kopie; de RD-omrekening is een benadering, geen RDNAPTRANS.</li>
        <li>Liander en Enexis worden bij iedere import live bevraagd en kunnen traag of onbereikbaar zijn; de vorige publicatie blijft dan staan.</li>
      </ul>
      <h2>Bronvermelding</h2>
      <ul className="plain-list">
        <li>
          Liander: <a href="https://www.liander.nl/over-ons/open-data" target="_blank" rel="noopener noreferrer">Liander open data</a>,
          laag Laagspanningskabel, onder CC BY 4.0.
        </li>
        <li>
          Enexis: middenspanningskabels via de{' '}
          <a href="https://geoservices.provinciegroningen.nl/server/rest/services/BasisdataExtern/EnergieEnexis/MapServer/2"
            target="_blank" rel="noopener noreferrer">provincie Groningen</a>.
        </li>
        <li>
          Stedin: <a href="https://www.stedin.net/zakelijk/open-data/liggingsdata-kabels-en-leidingen" target="_blank"
            rel="noopener noreferrer">open liggingsdata</a>, Middenspanningsverbindingen. Volgens Stedin vervangen deze
          gegevens geen KLIC-melding.
        </li>
        <li>
          Kaartachtergrond: © <a href="https://www.openstreetmap.org/copyright" target="_blank"
            rel="noopener noreferrer">OpenStreetMap-bijdragers</a>. Kaartcomponent: ArcGIS Maps SDK for JavaScript (Esri).
        </li>
      </ul>
    </section>
  );
}

export function NotFoundPage() {
  return (
    <section aria-labelledby="notfound-title">
      <h1 id="notfound-title">Pagina niet gevonden</h1>
      <p><Link to="/">Terug naar het overzicht</Link></p>
    </section>
  );
}
