import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './index.css'
import App from './App.tsx'
import { ErrorBoundary } from './shell/ErrorBoundary'

// After a new version is deployed, a tab opened before it still asks for the old
// screen files (their names carry a hash), which no longer exist; the host answers
// with index.html and the browser refuses it ("Expected a JavaScript module script
// but the server responded with text/html"). Reload once to pick up the new version.
// The flag stops a loop if the files really are missing; it clears after 30 seconds.
window.addEventListener('vite:preloadError', (event) => {
  const key = 'hms-reloaded-for-new-version'
  const last = Number(sessionStorage.getItem(key) ?? 0)
  if (Date.now() - last < 30_000) return
  event.preventDefault()
  sessionStorage.setItem(key, String(Date.now()))
  window.location.reload()
})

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
