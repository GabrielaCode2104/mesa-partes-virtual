import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { ProveedorDeInstitucion } from '../areas/comun/ContextoDeInstitucion'
import { simularApi } from '../pruebas/ayudas'
import { DisenoDeCelular, DisenoDelCatalogo } from './disenos'

/*
 * T382 (RNF-30, observación 9): desde 1024 px de ancho las pantallas del administrado dejan la columna de celular. El encabezado
 * ocupa todo el ancho y lleva la navegación (Casilla, Trámites y Mi cuenta) en lugar de la barra inferior; el contenido va dentro de
 * un ancho máximo de 72 rem; los párrafos no pasan de unos 70 caracteres por línea y la página reserva el espacio de la barra de
 * desplazamiento para que el ancho no salte.
 */

const INSTITUCION = { nombre: 'Colegio Los Andes', tipo: 'privada', subdominio: 'losandes', colorInstitucional: '#1F4E79' }
const ESTILOS = readFileSync(resolve(process.cwd(), 'src/estilos/componentes.css'), 'utf8')

/** Simula la ventana: con `ancho` de 1024 px o más cumple la consulta `(min-width: 1024px)`. */
function simularVentana(ancho: number) {
  vi.stubGlobal(
    'matchMedia',
    (consulta: string) => ({
      matches: /min-width:\s*(\d+)px/.test(consulta) && ancho >= Number(/min-width:\s*(\d+)px/.exec(consulta)?.[1]),
      media: consulta,
      addEventListener: () => undefined,
      removeEventListener: () => undefined,
      addListener: () => undefined,
      removeListener: () => undefined,
      onchange: null,
      dispatchEvent: () => false,
    }),
  )
}

function mostrar(diseno: 'celular' | 'catalogo', ancho: number | undefined, tieneCasilla = true, nombre = INSTITUCION.nombre) {
  if (ancho !== undefined) simularVentana(ancho)
  const api = simularApi({
    'GET /institucion/actual': () => Response.json({ ...INSTITUCION, nombre }),
    'GET /cuenta': () => Response.json({ roles: ['administrado'], tieneCasilla }),
  })
  const elemento =
    diseno === 'celular' ? <DisenoDeCelular cliente={api.cliente} /> : <DisenoDelCatalogo cliente={api.cliente} />
  const enrutador = createMemoryRouter([{ element: elemento, children: [{ path: '*', element: <p>Contenido</p> }] }], {
    initialEntries: ['/casilla'],
  })
  return render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ProveedorDeInstitucion cliente={api.cliente}>
        <RouterProvider router={enrutador} />
      </ProveedorDeInstitucion>
    </QueryClientProvider>,
  )
}

afterEach(() => vi.unstubAllGlobals())

describe('escritorio del administrado, desde 1024 px (RNF-30)', () => {
  it('el encabezado lleva la navegación con Casilla, Trámites y Mi cuenta', async () => {
    mostrar('celular', 1280)
    await screen.findByText('Contenido')

    const encabezado = await screen.findByRole('banner')
    const navegacion = await within(encabezado).findByRole('navigation', { name: 'Navegación principal' })
    expect(within(navegacion).getAllByRole('link').map((enlace) => enlace.textContent)).toEqual(['Casilla', 'Trámites', 'Mi cuenta'])
    expect(within(navegacion).getByRole('link', { name: 'Casilla' })).toHaveAttribute('aria-current', 'page')
  })

  // T507 (FR-319 d): el nombre con tildes y Ñ llega al encabezado de la casilla tal como lo guardó la institución.
  it.each(['celular', 'catalogo'] as const)('el encabezado de «%s» conserva las tildes y la Ñ del nombre de la institución', async (diseno) => {
    const nombre = 'I.E. Ñandú Señora de la Asunción – Año Único'
    mostrar(diseno, 1280, true, nombre)
    await screen.findByText('Contenido')

    const encabezado = await screen.findByRole('banner')
    expect(await within(encabezado).findByText(nombre)).toHaveAttribute('title', nombre)
    expect(encabezado.textContent).not.toMatch(/[�]|Ã|Â/)
  })

  it('no hay barra de navegación inferior: la única navegación está en el encabezado', async () => {
    mostrar('celular', 1280)
    await screen.findByText('Contenido')
    await screen.findByRole('navigation', { name: 'Navegación principal' })

    expect(screen.getAllByRole('navigation')).toHaveLength(1)
    expect(screen.getByRole('navigation').closest('header')).not.toBeNull()
  })

  it('el catálogo con sesión y casilla también lleva la navegación en el encabezado', async () => {
    mostrar('catalogo', 1280)
    await screen.findByText('Contenido')

    const encabezado = await screen.findByRole('banner')
    expect(await within(encabezado).findByRole('navigation', { name: 'Navegación principal' })).toBeInTheDocument()
  })

  it('sin casilla activa el encabezado no lleva navegación', async () => {
    mostrar('celular', 1280, false)
    await screen.findByText('Contenido')
    await screen.findByRole('banner')

    expect(screen.queryByRole('navigation')).not.toBeInTheDocument()
  })

  it('en 1024 px justos ya es escritorio', async () => {
    mostrar('celular', 1024)
    await screen.findByText('Contenido')

    expect(await within(await screen.findByRole('banner')).findByRole('navigation')).toBeInTheDocument()
  })

  it('en 1023 px todavía es celular', async () => {
    mostrar('celular', 1023)
    await screen.findByText('Contenido')

    expect((await screen.findByRole('navigation')).closest('header')).toBeNull()
  })

  it('el encabezado ocupa todo el ancho y el contenido va centrado con un ancho máximo de 72 rem', async () => {
    const { container } = mostrar('celular', 1280)
    await screen.findByText('Contenido')

    const columna = container.firstElementChild?.firstElementChild
    expect(columna).toHaveClass('lg:max-w-none')
    expect(columna).toHaveClass('lg:border-x-0')
    expect(screen.getByRole('main')).toHaveClass('lg:mx-auto', 'lg:w-full', 'lg:max-w-6xl')
    // En Tailwind max-w-6xl son 72 rem: lo que pide RNF-30.
    const encabezado = await screen.findByRole('banner')
    expect(columna?.contains(encabezado)).toBe(true)
    expect(encabezado).not.toHaveClass('max-w-6xl')
  })
})

describe('celular y tableta del administrado (menos de 1024 px)', () => {
  it('mantienen la barra de navegación inferior y el encabezado sin navegación', async () => {
    mostrar('celular', 768)
    await screen.findByText('Contenido')

    const navegacion = await screen.findByRole('navigation', { name: 'Navegación principal' })
    expect(navegacion.closest('header')).toBeNull()
    expect(within(screen.getByRole('banner')).queryByRole('navigation')).not.toBeInTheDocument()
  })

  it('sin matchMedia (navegadores sin soporte) se ve como celular', async () => {
    mostrar('celular', undefined)
    await screen.findByText('Contenido')

    expect((await screen.findByRole('navigation', { name: 'Navegación principal' })).closest('header')).toBeNull()
  })
})

describe('hoja de estilos del escritorio del administrado (RNF-30)', () => {
  it('la página reserva siempre el espacio de la barra de desplazamiento', () => {
    expect(ESTILOS).toMatch(/html\s*\{[^}]*scrollbar-gutter:\s*stable/)
  })

  it('desde 1024 px los párrafos no pasan de unos 70 caracteres por línea', () => {
    expect(ESTILOS).toMatch(/@media\s*\(min-width:\s*64rem\)\s*\{[^}]*p\s*\{[^}]*max-width:\s*70ch/s)
  })
})
