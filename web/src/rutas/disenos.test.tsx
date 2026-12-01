import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import type { ReactElement } from 'react'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { describe, expect, it } from 'vitest'
import { ProveedorDeInstitucion } from '../areas/comun/ContextoDeInstitucion'
import { renderizar, simularApi } from '../pruebas/ayudas'
import { DisenoDeAcceso, DisenoDeCelular, DisenoDeEscritorioDeInstitucion, DisenoDeEscritorioDePlataforma } from './disenos'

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

  function mostrarCelular(tieneCasilla: boolean) {
    const api = simularApi({
      'GET /institucion/actual': () => Response.json(INSTITUCION),
      'GET /cuenta': () => Response.json({ roles: ['administrado'], tieneCasilla }),
    })
    const consultas = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    const enrutador = createMemoryRouter(
      [{ element: <DisenoDeCelular cliente={api.cliente} />, children: [{ path: '/', element: <p>Contenido</p> }] }],
      { initialEntries: ['/'] },
    )

    return render(
      <QueryClientProvider client={consultas}>
        <ProveedorDeInstitucion cliente={api.cliente}>
          <RouterProvider router={enrutador} />
        </ProveedorDeInstitucion>
      </QueryClientProvider>,
    )
  }

  it('con casilla activa muestra la navegación inferior con Casilla y Mi cuenta (T098, T115, T176), y sin Trámites', async () => {
    mostrarCelular(true)
    await screen.findByText('Contenido')

    const navegacion = await screen.findByRole('navigation', { name: 'Navegación principal' })
    expect(within(navegacion).getByRole('link', { name: 'Casilla' })).toHaveAttribute('href', '/casilla')
    expect(within(navegacion).getByRole('link', { name: 'Mi cuenta' })).toHaveAttribute('href', '/cuenta')
    expect(within(navegacion).queryByText(/trámites/i)).toBeNull()
  })

  it('sin casilla activa no muestra la pestaña Casilla ni una navegación de una sola pestaña (T176)', async () => {
    mostrarCelular(false)
    await screen.findByText('Contenido')

    expect(screen.queryByRole('link', { name: 'Casilla' })).toBeNull()
    expect(screen.queryByRole('navigation', { name: 'Navegación principal' })).toBeNull()
  })
})

function mostrarConInstitucion(diseno: ReactElement) {
  const api = simularApi({ 'GET /institucion/actual': () => Response.json(INSTITUCION) })
  const consultas = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  const enrutador = createMemoryRouter([{ element: diseno, children: [{ path: '/', element: <p>Contenido</p> }] }], { initialEntries: ['/'] })
  return render(
    <QueryClientProvider client={consultas}>
      <ProveedorDeInstitucion cliente={api.cliente}>
        <RouterProvider router={enrutador} />
      </ProveedorDeInstitucion>
    </QueryClientProvider>,
  )
}

describe('DisenoDeCelular (T098, versión 24 del lienzo, FR-018)', () => {
  it('el encabezado de la casilla lleva «Cerrar sesión» y las pantallas de acceso no', async () => {
    mostrarConInstitucion(<DisenoDeCelular />)
    const encabezado = await screen.findByRole('banner')

    expect(within(encabezado).getByRole('button', { name: 'Cerrar sesión' })).toBeInTheDocument()
  })
})

describe('DisenoDeEscritorioDeInstitucion (T146, FR-018)', () => {
  it('el encabezado del personal con sesión lleva el botón «Cerrar sesión» junto al nombre de la institución', async () => {
    mostrarConInstitucion(<DisenoDeEscritorioDeInstitucion />)
    await screen.findByText('Contenido')

    const encabezado = await screen.findByRole('banner')
    expect(encabezado).toHaveTextContent('Colegio Los Andes')
    expect(within(encabezado).getByRole('button', { name: 'Cerrar sesión' })).toBeInTheDocument()
  })

  it('las pantallas de acceso (sin sesión) no ofrecen cerrar sesión', async () => {
    mostrarConInstitucion(<DisenoDeAcceso />)
    await screen.findByText('Contenido')

    expect(screen.queryByRole('button', { name: 'Cerrar sesión' })).toBeNull()
  })
})

describe('DisenoDeEscritorioDePlataforma', () => {
  it('con sesión, el encabezado lleva el botón «Cerrar sesión» y la dirección de la plataforma (T146)', () => {
    renderizar(<DisenoDeEscritorioDePlataforma conSesion />)

    const encabezado = screen.getByRole('banner')
    expect(encabezado).toHaveTextContent('Mesa de Partes Virtual · Plataforma')
    expect(encabezado).toHaveTextContent(window.location.hostname)
    expect(screen.getByRole('button', { name: 'Cerrar sesión' })).toBeInTheDocument()
  })

  it('en las pantallas de acceso (sin sesión) el encabezado no ofrece cerrar sesión', () => {
    renderizar(<DisenoDeEscritorioDePlataforma />)

    expect(screen.getByRole('banner')).toHaveTextContent('Mesa de Partes Virtual · Plataforma')
    expect(screen.queryByRole('button', { name: 'Cerrar sesión' })).toBeNull()
  })
})
