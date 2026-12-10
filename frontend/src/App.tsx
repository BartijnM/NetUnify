import { useState } from 'react';
import { createBrowserRouter, RouterProvider, type RouteObject } from 'react-router';
import type { NetUnifyApi } from './api/netunify';
import { Layout } from './components/Layout';
import { JobDetailPage } from './jobs/JobDetailPage';
import { JobsPage } from './jobs/JobsPage';
import { MapPage } from './map/MapPage';
import { OverviewPage } from './pages/OverviewPage';
import { AboutPage, NotFoundPage } from './pages/StaticPages';
import { RequireSession } from './session/RequireSession';
import { SessionProvider } from './session/SessionContext';

export const routes: RouteObject[] = [
  {
    element: <Layout />,
    children: [
      {
        // Schermen met brongegevens; zonder sessie verschijnt hier het aanmeldformulier.
        element: <RequireSession />,
        children: [
          { index: true, element: <OverviewPage /> },
          { path: 'jobs', element: <JobsPage /> },
          { path: 'jobs/:jobId', element: <JobDetailPage /> },
          { path: 'kaart', element: <MapPage /> },
        ],
      },
      { path: 'over', element: <AboutPage /> },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
];

export function App({ api }: { api: NetUnifyApi }) {
  const [router] = useState(() => createBrowserRouter(routes));
  return (
    <SessionProvider api={api}>
      <RouterProvider router={router} />
    </SessionProvider>
  );
}
