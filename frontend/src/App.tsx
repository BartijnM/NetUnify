import { useState } from 'react';
import { createBrowserRouter, RouterProvider, type RouteObject } from 'react-router';
import type { NetUnifyApi } from './api/netunify';
import { Layout } from './components/Layout';
import { OverviewPage } from './pages/OverviewPage';
import { AboutPage, NotFoundPage, PlannedPage } from './pages/StaticPages';
import { SessionProvider } from './session/SessionContext';

export const routes: RouteObject[] = [
  {
    element: <Layout />,
    children: [
      { index: true, element: <OverviewPage /> },
      {
        path: 'jobs',
        element: (
          <PlannedPage title="Jobs" branch="features/frontend-jobs">
            <p>Echte importjobs, detail, annuleren en retry volgen in deze branch.</p>
          </PlannedPage>
        ),
      },
      {
        path: 'kaart',
        element: (
          <PlannedPage title="Kaart en inzichten" branch="features/frontend-kaart-inzichten">
            <p>De ArcGIS-kaart met bronlagen, filters en kwaliteitsinzichten volgt in deze branch.</p>
          </PlannedPage>
        ),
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
