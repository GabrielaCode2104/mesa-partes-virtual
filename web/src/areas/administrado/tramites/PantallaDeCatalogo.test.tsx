import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeCatalogo } from './PantallaDeCatalogo'

const LISTAR = 'GET /tramites'
const ID_CONSTANCIA = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b61'

const TRAMITES = [
  {
    id: ID_CONSTANCIA,
    nombre: 'Constancia de estudios',
    descripcion: 'Documento que acredita los estudios del año en curso.',
    costo: '15.00',
    plazoDiasHabiles: 3,
    area: 'Secretaría académica',
    requisitos: [],
  },
  {
    id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b62',
    nombre: 'Constancia de matrícula',
    descripcion: 'Acredita la matrícula del año escolar.',
    costo: '0.00',
    plazoDiasHabiles: 1,
    area: 'Mesa de partes',
    requisitos: [],
  },
]

function mostrar(rotulo: 'TUPA' | 'Tarifario' = 'TUPA', respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({ [LISTAR]: () => Response.json({ tramites: TRAMITES }), ...respuestas })
  renderizar(<PantallaDeCatalogo cliente={api.cliente} rotulo={rotulo} />, { ruta: '/tramites' })
  return api
}

/** Pantalla 37 (T223, FR-205, FR-274, RNF-16): catálogo público de trámites, sin sesión. */
describe('PantallaDeCatalogo', () => {
  it('mientras carga avisa con un estado ocupado', () => {
    mostrar('TUPA', { [LISTAR]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true')
    expect(screen.getByRole('status')).toHaveTextContent('Cargando los trámites')
  })

  it('en una institución pública el encabezado dice TUPA y en una privada, Tarifario', async () => {
    mostrar('TUPA')
    expect(await screen.findByRole('heading', { level: 1, name: /TUPA/ })).toBeInTheDocument()
  })

  it('en una institución privada el rótulo es Tarifario y no aparece TUPA', async () => {
    mostrar('Tarifario')

    expect(await screen.findByRole('heading', { level: 1, name: /Tarifario/ })).toBeInTheDocument()
    expect(screen.queryByText(/TUPA/)).not.toBeInTheDocument()
  })

  it('muestra cada trámite con su costo, plazo y área, y el gratuito como Gratuito', async () => {
    mostrar()

    const tarjetas = await screen.findAllByRole('article')
    expect(tarjetas).toHaveLength(2)
    expect(within(tarjetas[0]!).getByRole('heading', { name: 'Constancia de estudios' })).toBeInTheDocument()
    // T413 (lienzo versión 41): «costo · plazo» en una línea y «Área …» debajo.
    expect(within(tarjetas[0]!).getByText('S/ 15.00 · 3 días hábiles')).toBeInTheDocument()
    expect(within(tarjetas[0]!).getByText('Área Secretaría académica')).toBeInTheDocument()
    expect(within(tarjetas[1]!).getByText('Gratuito · 1 día hábil')).toBeInTheDocument()
  })

  it('T413: en escritorio el catálogo es una cuadrícula de 3 columnas de 65 rem con migas «Inicio / Trámites» (RNF-31)', async () => {
    mostrar()

    const lista = await screen.findByRole('list')
    expect(lista).toHaveClass('grid', 'lg:grid-cols-3')
    expect(document.querySelector('[data-ancho="catalogo"]')).toHaveClass('lg:max-w-[65rem]')
    const migas = screen.getByRole('navigation', { name: 'Ruta de navegación' })
    expect(within(migas).getByRole('link', { name: 'Inicio' })).toHaveAttribute('href', '/')
    expect(within(migas).getByText('Trámites')).toHaveAttribute('aria-current', 'page')
  })

  it('cada trámite enlaza a su detalle con «Ver detalle y requisitos» (enmienda 6)', async () => {
    const usuario = userEvent.setup()
    mostrar()

    const enlace = await screen.findByRole('link', { name: 'Ver detalle y requisitos de Constancia de estudios' })
    expect(enlace).toHaveTextContent('Ver detalle y requisitos')
    await usuario.click(enlace)

    expect(screen.getByTestId('ruta')).toHaveTextContent(`/tramites/${ID_CONSTANCIA}`)
  })

  it('sin trámites publicados explica que la institución aún no los publicó', async () => {
    mostrar('TUPA', { [LISTAR]: () => Response.json({ tramites: [] }) })

    expect(await screen.findByText('Aún no hay trámites publicados')).toBeInTheDocument()
    expect(screen.queryByRole('article')).not.toBeInTheDocument()
  })

  it('si falla la carga muestra el error con un botón para reintentar que vuelve a pedir la lista', async () => {
    const usuario = userEvent.setup()
    let fallar = true
    const api = mostrar('TUPA', {
      [LISTAR]: () => (fallar ? problema(500, 'error_interno') : Response.json({ tramites: TRAMITES })),
    })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    fallar = false
    await usuario.click(screen.getByRole('button', { name: 'Reintentar' }))

    expect(await screen.findAllByRole('article')).toHaveLength(2)
    expect(api.veces(LISTAR)).toBe(2)
  })
})
