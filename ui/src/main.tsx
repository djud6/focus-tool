import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './index.css'
import App from './App.tsx'
import { MiniTimer } from './mini/MiniTimer.tsx'

// The desktop shell opens the same page a second time as the mini timer window.
const mini = new URLSearchParams(location.search).get('view') === 'mini'
if (mini) document.documentElement.classList.add('mini-window')

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    {mini ? <MiniTimer /> : <App />}
  </StrictMode>,
)
