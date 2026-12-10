import type { ReactNode } from 'react';
import { Link } from 'react-router';
import { CASE_BOUNDARY } from '../components/Layout';

/** Tijdelijke, eerlijk gelabelde plek; geen fictieve gegevens. */
export function PlannedPage({ title, branch, children }: { title: string; branch: string; children: ReactNode }) {
  return (
    <section aria-labelledby="planned-title">
      <h1 id="planned-title">{title}</h1>
      <p className="notice">Dit scherm wordt gebouwd in <code>{branch}</code>. Er worden hier geen voorbeeld- of fictieve gegevens getoond.</p>
      {children}
    </section>
  );
}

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
