import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor, within } from '@testing-library/react'
import type { ReactElement } from 'react'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { describe, expect, it } from 'vitest'
import { ProveedorDeInstitucion } from '../areas/comun/ContextoDeInstitucion'
import { problema, renderizar, simularApi } from '../pruebas/ayudas'
import { DisenoDeAcceso, DisenoDeCelular, DisenoDelCatalogo, DisenoDeEscritorioDeInstitucion, DisenoDeEscritorioDePlataforma } from './disenos'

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

  it('T425: en escritorio el fondo es el del prototipo (token fondo-escritorio) y la columna no lo tapa', async () => {
    const api = simularApi({ 'GET /institucion/actual': () => Response.json(INSTITUCION) })
    const enrutador = createMemoryRouter([{ element: <DisenoDeAcceso />, children: [{ path: '/', element: <p>Contenido</p> }] }])
    const { container } = render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <ProveedorDeInstitucion cliente={api.cliente}>
          <RouterProvider router={enrutador} />
        </ProveedorDeInstitucion>
      </QueryClientProvider>,
    )
    await screen.findByText('Contenido')

    const fondo = container.firstElementChild
    expect(fondo).toHaveClass('lg:bg-fondo-escritorio')
    expect(fondo).not.toHaveClass('lg:bg-pergamino')
    expect(fondo?.firstElementChild).toHaveClass('lg:bg-transparent')
    expect(readFileSync(resolve(process.cwd(), 'src/estilos/tokens.css'), 'utf8')).toMatch(/--color-fondo-escritorio:\s*#efe6d2/i)
  })

  function mostrarCelular(tieneCasilla: boolean, ruta = '/') {
    const api = simularApi({
      'GET /institucion/actual': () => Response.json(INSTITUCION),
      'GET /cuenta': () => Response.json({ roles: ['administrado'], tieneCasilla }),
    })
    const consultas = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    const enrutador = createMemoryRouter(
      [{ element: <DisenoDeCelular cliente={api.cliente} />, children: [{ path: '*', element: <p>Contenido</p> }] }],
      { initialEntries: [ruta] },
    )

    return render(
      <QueryClientProvider client={consultas}>
        <ProveedorDeInstitucion cliente={api.cliente}>
          <RouterProvider router={enrutador} />
        </ProveedorDeInstitucion>
      </QueryClientProvider>,
    )
  }

  it('con casilla activa muestra la navegación inferior con Casilla, Trámites y Mi cuenta (T365, FR-279)', async () => {
    mostrarCelular(true)
    await screen.findByText('Contenido')

    const navegacion = await screen.findByRole('navigation', { name: 'Navegación principal' })
    const enlaces = within(navegacion).getAllByRole('link')
    expect(enlaces.map((enlace) => enlace.textContent)).toEqual(['Casilla', 'Trámites', 'Mi cuenta'])
    expect(within(navegacion).getByRole('link', { name: 'Casilla' })).toHaveAttribute('href', '/casilla')
    expect(within(navegacion).getByRole('link', { name: 'Trámites' })).toHaveAttribute('href', '/tramites')
    expect(within(navegacion).getByRole('link', { name: 'Mi cuenta' })).toHaveAttribute('href', '/cuenta')
  })

  it('marca Trámites también dentro de un trámite, como al presentarlo (T365)', async () => {
    mostrarCelular(true, '/tramites/t1/presentar')
    await screen.findByText('Contenido')

    const navegacion = await screen.findByRole('navigation', { name: 'Navegación principal' })
    expect(within(navegacion).getByRole('link', { name: 'Trámites' })).toHaveAttribute('aria-current', 'page')
    expect(within(navegacion).getByRole('link', { name: 'Casilla' })).not.toHaveAttribute('aria-current')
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

describe('DisenoDelCatalogo (T365, FR-279)', () => {
  function mostrarCatalogo(cuenta: () => Response) {
    const api = simularApi({ 'GET /institucion/actual': () => Response.json(INSTITUCION), 'GET /cuenta': cuenta })
    const consultas = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    const enrutador = createMemoryRouter(
      [{ element: <DisenoDelCatalogo cliente={api.cliente} />, children: [{ path: '*', element: <p>Catálogo</p> }] }],
      { initialEntries: ['/tramites/t1'] },
    )
    return render(
      <QueryClientProvider client={consultas}>
        <ProveedorDeInstitucion cliente={api.cliente}>
          <RouterProvider router={enrutador} />
        </ProveedorDeInstitucion>
      </QueryClientProvider>,
    )
  }

  it('con sesión y casilla, el detalle de un trámite lleva la navegación con Trámites marcada', async () => {
    mostrarCatalogo(() => Response.json({ roles: ['administrado'], tieneCasilla: true }))
    await screen.findByText('Catálogo')

    const navegacion = await screen.findByRole('navigation', { name: 'Navegación principal' })
    expect(within(navegacion).getByRole('link', { name: 'Trámites' })).toHaveAttribute('aria-current', 'page')
  })

  it('sin sesión el catálogo público no muestra navegación', async () => {
    mostrarCatalogo(() => problema(401, 'no_autenticado'))
    await screen.findByText('Catálogo')

    await waitFor(() => expect(screen.queryByRole('navigation', { name: 'Navegación principal' })).toBeNull())
  })
})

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

  it('T521: el título de la plataforma es un enlace al panel', () => {
    renderizar(<DisenoDeEscritorioDePlataforma conSesion />, { ruta: '/plataforma/cuenta' })

    expect(within(screen.getByRole('banner')).getByRole('link', { name: 'Mesa de Partes Virtual · Plataforma' })).toHaveAttribute('href', '/plataforma')
  })

  it('T521: una pantalla secundaria con sesión ofrece «Volver al panel» como enlace', () => {
    renderizar(<DisenoDeEscritorioDePlataforma conSesion />, { ruta: '/plataforma/cuenta' })

    expect(screen.getByRole('link', { name: 'Volver al panel' })).toHaveAttribute('href', '/plataforma')
    expect(screen.queryByRole('button', { name: 'Volver al panel' })).toBeNull()
  })

  it('T521: en el panel mismo y en las pantallas de acceso no hay «Volver al panel»', () => {
    const { unmount } = renderizar(<DisenoDeEscritorioDePlataforma conSesion />, { ruta: '/plataforma' })
    expect(screen.queryByRole('link', { name: 'Volver al panel' })).toBeNull()
    unmount()

    renderizar(<DisenoDeEscritorioDePlataforma />, { ruta: '/ingresar' })
    expect(screen.queryByRole('link', { name: 'Volver al panel' })).toBeNull()
  })

  it('en las pantallas de acceso (sin sesión) el encabezado no ofrece cerrar sesión', () => {
    renderizar(<DisenoDeEscritorioDePlataforma />)

    expect(screen.getByRole('banner')).toHaveTextContent('Mesa de Partes Virtual · Plataforma')
    expect(screen.queryByRole('button', { name: 'Cerrar sesión' })).toBeNull()
  })
})
