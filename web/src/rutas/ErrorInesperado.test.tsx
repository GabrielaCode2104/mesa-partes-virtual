import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { createMemoryRouter, RouterProvider, type RouteObject } from 'react-router'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { crearClienteDeApi } from '../api/cliente'
import { crearRutas } from './rutas'
import { ErrorInesperado } from './ErrorInesperado'
import type { Acceso } from './areas'

const TEXTO_TECNICO = 'Detalle técnico secreto: columna_x es null'

let debeFallar = true

/** Pantalla que falla al dibujarse la primera vez (RNF-16, T163); si `debeFallar` baja a false, se dibuja bien. */
function PantallaQueFalla() {
  if (debeFallar) {
    throw new Error(TEXTO_TECNICO)
  }
  return <p>Pantalla recuperada</p>
}

function cliente() {
  return crearClienteDeApi({
    baseUrl: 'http://institucion.prueba/api',
    fetch: vi.fn<typeof fetch>(async () => Response.json({ nombre: 'Colegio Los Andes', tipo: 'privada', subdominio: 'losandes', colorInstitucional: '#1F4E79' })),
  })
}

/** Agrega una ruta que falla bajo la raíz de cada acceso, igual que lo haría una pantalla real. */
function enrutadorConFalla(acceso: Acceso) {
  const rutas = crearRutas(acceso, cliente())
  const raiz = rutas[0] as RouteObject
  raiz.children = [...(raiz.children ?? []), { path: '/falla', element: <PantallaQueFalla /> }]
  return createMemoryRouter(rutas, { initialEntries: ['/falla'] })
}

afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllEnvs()
  debeFallar = true
})

describe('ErrorInesperado en la raíz de cada acceso (RNF-16, T163)', () => {
  it.each<[Acceso, string]>([
    ['institucion', '/'],
    ['plataforma', '/plataforma'],
  ])('en el acceso %s muestra un mensaje en español con las dos acciones y sin detalles técnicos', async (acceso, inicio) => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
    render(<RouterProvider router={enrutadorConFalla(acceso)} />)

    expect(await screen.findByRole('heading', { name: 'Algo salió mal' })).toBeInTheDocument()
    expect(screen.getByText(/No pudimos mostrar esta página/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Intentar de nuevo' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Volver al inicio' })).toHaveAttribute('href', inicio)
    // Nada de la pantalla técnica del router: ni su título en inglés, ni la pila, ni el texto del error.
    expect(screen.queryByText(/Unexpected Application Error/i)).not.toBeInTheDocument()
    expect(screen.queryByText(/Hey developer/i)).not.toBeInTheDocument()
    expect(document.body.textContent).not.toContain(TEXTO_TECNICO)
    expect(document.body.textContent).not.toMatch(/\bat \w+.*\.tsx?:\d+/)
  })

  it('«Intentar de nuevo» vuelve a dibujar la ruta y, si ya no falla, la muestra', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
    render(<RouterProvider router={enrutadorConFalla('plataforma')} />)
    await screen.findByRole('heading', { name: 'Algo salió mal' })

    debeFallar = false
    await userEvent.click(screen.getByRole('button', { name: 'Intentar de nuevo' }))

    expect(await screen.findByText('Pantalla recuperada')).toBeInTheDocument()
  })

  it('«Volver al inicio» lleva al inicio del acceso', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
    const enrutador = enrutadorConFalla('plataforma')
    render(<RouterProvider router={enrutador} />)
    await screen.findByRole('heading', { name: 'Algo salió mal' })

    await userEvent.click(screen.getByRole('link', { name: 'Volver al inicio' }))

    expect(enrutador.state.location.pathname).toBe('/plataforma')
  })
})

describe('registro del error en la consola', () => {
  function pintar() {
    const enrutador = createMemoryRouter(
      [{ path: '/', element: <PantallaQueFalla />, errorElement: <ErrorInesperado inicio="/" /> }],
      { initialEntries: ['/'] },
    )
    render(<RouterProvider router={enrutador} />)
  }

  function registrosDelError(consola: { mock: { calls: unknown[][] } }) {
    return consola.mock.calls.filter((llamada) => String(llamada[0]).startsWith('Error inesperado en la pantalla'))
  }

  it('en desarrollo registra el error en la consola', async () => {
    vi.stubEnv('DEV', true)
    const consola = vi.spyOn(console, 'error').mockImplementation(() => undefined)
    pintar()
    await screen.findByRole('heading', { name: 'Algo salió mal' })

    expect(registrosDelError(consola)).toHaveLength(1)
  })

  it('en producción no registra nada propio en la consola', async () => {
    vi.stubEnv('DEV', false)
    const consola = vi.spyOn(console, 'error').mockImplementation(() => undefined)
    pintar()
    await screen.findByRole('heading', { name: 'Algo salió mal' })

    expect(registrosDelError(consola)).toHaveLength(0)
  })
})
