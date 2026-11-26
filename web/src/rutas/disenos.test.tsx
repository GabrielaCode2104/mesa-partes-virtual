import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { describe, expect, it } from 'vitest'
import { ProveedorDeInstitucion } from '../areas/comun/ContextoDeInstitucion'
import { simularApi } from '../pruebas/ayudas'
import { DisenoDeCelular } from './disenos'

const INSTITUCION = { nombre: 'Colegio Los Andes', tipo: 'privada', subdominio: 'losandes', colorInstitucional: '#1F4E79' }

describe('DisenoDeCelular', () => {
  it('es adaptable: en una pantalla ancha es una columna centrada de ancho máximo sobre papel viejo', async () => {
    const api = simularApi({ 'GET /institucion/actual': () => Response.json(INSTITUCION) })
    const consultas = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    const enrutador = createMemoryRouter(
      [{ element: <DisenoDeCelular />, children: [{ path: '/', element: <p>Contenido</p> }] }],
      { initialEntries: ['/'] },
    )

    const { container } = render(
      <QueryClientProvider client={consultas}>
        <ProveedorDeInstitucion cliente={api.cliente}>
          <RouterProvider router={enrutador} />
        </ProveedorDeInstitucion>
      </QueryClientProvider>,
    )
    await screen.findByText('Contenido')

    const fondo = container.firstElementChild
    expect(fondo).toHaveClass('bg-papel-viejo', 'min-h-dvh')
    const columna = fondo?.firstElementChild
    expect(columna).toHaveClass('mx-auto', 'w-full', 'max-w-lg', 'bg-pergamino')
  })

  it('no muestra la navegación inferior mientras sus pantallas (casilla y mi cuenta) no existan', async () => {
    const api = simularApi({ 'GET /institucion/actual': () => Response.json(INSTITUCION) })
    const consultas = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    const enrutador = createMemoryRouter(
      [{ element: <DisenoDeCelular />, children: [{ path: '/', element: <p>Contenido</p> }] }],
      { initialEntries: ['/'] },
    )

    render(
      <QueryClientProvider client={consultas}>
        <ProveedorDeInstitucion cliente={api.cliente}>
          <RouterProvider router={enrutador} />
        </ProveedorDeInstitucion>
      </QueryClientProvider>,
    )
    await screen.findByText('Contenido')

    expect(screen.queryByRole('navigation', { name: 'Navegación principal' })).toBeNull()
  })
})
