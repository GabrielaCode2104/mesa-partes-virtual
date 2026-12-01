import { QueryClientProvider } from '@tanstack/react-query'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { RouterProvider } from 'react-router'
import { crearClienteDeConsultas } from './api/consultas'
import './estilos/index.css'
import { crearEnrutadorDelNavegador } from './rutas/rutas'

const contenedor = document.getElementById('raiz')
if (!contenedor) {
  throw new Error('No se encontró el elemento #raiz en index.html')
}

const clienteDeConsultas = crearClienteDeConsultas()
const enrutador = crearEnrutadorDelNavegador()

createRoot(contenedor).render(
  <StrictMode>
    <QueryClientProvider client={clienteDeConsultas}>
      <RouterProvider router={enrutador} />
    </QueryClientProvider>
  </StrictMode>,
)
