import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './estilos/index.css'

// Esqueleto de T015: el router por áreas y el contexto de institución llegan en T070.
const contenedor = document.getElementById('raiz')
if (!contenedor) {
  throw new Error('No se encontró el elemento #raiz en index.html')
}

createRoot(contenedor).render(
  <StrictMode>
    <main>
      <h1>Mesa de Partes Virtual</h1>
    </main>
  </StrictMode>,
)
