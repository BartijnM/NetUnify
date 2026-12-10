import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { NetUnifyApi } from './api/netunify';
import { App } from './App';
import './styles.css';

const root = document.getElementById('root');
if (!root) throw new Error('Root-element ontbreekt.');

createRoot(root).render(
  <StrictMode>
    <App api={new NetUnifyApi()} />
  </StrictMode>,
);
