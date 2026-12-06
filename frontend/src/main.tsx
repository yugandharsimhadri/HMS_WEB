import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './index.css'
import App from './App.tsx'
import { ErrorBoundary } from './shell/ErrorBoundary'

// Outside StrictMode's child, and outside App: a boundary only catches what
// renders *below* it, so anything above would be uncatchable.
createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ErrorBoundary>
      <App />
    </ErrorBoundary>
  </StrictMode>,
)

// The service worker that makes the app installable from Chrome and Edge - see public/sw.js
// for what it does (an offline page, nothing else cached). Production builds only, so the
// dev server's hot reload is never served through it. A failure only means "not
// installable"; the app itself works the same either way.
if (import.meta.env.PROD && 'serviceWorker' in navigator) {
  window.addEventListener('load', () => {
    navigator.serviceWorker.register('/sw.js').catch(() => {})
  })
}
