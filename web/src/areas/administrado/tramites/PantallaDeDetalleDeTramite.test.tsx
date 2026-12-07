import { screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeDetalleDeTramite } from './PantallaDeDetalleDeTramite'

const ID = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b61'
const OBTENER = `GET /tramites/${ID}`

const TRAMITE = {
  id: ID,
  nombre: 'Traslado',
  descripcion: 'Solicitud para trasladar al estudiante a otra institución.',
  costo: '20.00',
  plazoDiasHabiles: 7,
  area: 'Dirección',
  requisitos: [
    { id: 'r1', texto: 'Constancia de vacante de la institución de destino', obligatorio: true, modalidad: 'adjuntar', nombreDocumento: 'Constancia de vacante', condicion: 'siempre' },
    { id: 'r2', texto: 'Declaro bajo juramento que los datos son ciertos', obligatorio: true, modalidad: 'declarar', condicion: 'siempre' },
    { id: 'r3', texto: 'Carta poder simple del padre o la madre', obligatorio: true, modalidad: 'adjuntar', nombreDocumento: 'Carta poder simple', condicion: 'representante_no_padre_madre' },
  ],
}

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({ [OBTENER]: () => Response.json(TRAMITE), ...respuestas })
  renderizar(<PantallaDeDetalleDeTramite cliente={api.cliente} tramiteId={ID} rotulo="TUPA" />, { ruta: `/tramites/${ID}` })
  return api
}

/** Pantalla 38 (T223, FR-205, FR-270, FR-271, RNF-16): detalle público del trámite con sus requisitos, costo y plazo. */
describe('PantallaDeDetalleDeTramite', () => {
  it('mientras carga avisa con un estado ocupado', () => {
    mostrar({ [OBTENER]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true')
  })

  it('muestra el nombre, el costo, el plazo y el área', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { level: 1, name: 'Traslado' })).toBeInTheDocument()
    expect(screen.getByText('S/ 20.00')).toBeInTheDocument()
    expect(screen.getByText('7 días hábiles')).toBeInTheDocument()
    expect(screen.getByText('Dirección')).toBeInTheDocument()
  })

  it('T414: en escritorio es un ancho de 65 rem con migas, los requisitos a la izquierda y la tarjeta lateral con el botón al ancho de su texto (RNF-31)', async () => {
    mostrar()
    await screen.findByRole('heading', { level: 1, name: 'Traslado' })

    expect(document.querySelector('[data-ancho="catalogo"]')).toHaveClass('lg:max-w-[65rem]')
    const migas = screen.getByRole('navigation', { name: 'Ruta de navegación' })
    expect(within(migas).getByRole('link', { name: 'Inicio' })).toHaveAttribute('href', '/')
    expect(within(migas).getByRole('link', { name: 'Trámites' })).toHaveAttribute('href', '/tramites')
    expect(within(migas).getByText('Traslado')).toHaveAttribute('aria-current', 'page')

    const lateral = within(screen.getByRole('complementary', { name: 'Resumen del trámite' }))
    expect(lateral.getByText('Costo')).toBeInTheDocument()
    expect(lateral.getByText('S/ 20.00')).toBeInTheDocument()
    expect(lateral.getByText('Plazo')).toBeInTheDocument()
    expect(lateral.getByText('7 días hábiles')).toBeInTheDocument()
    expect(lateral.getByText('Área')).toBeInTheDocument()
    expect(lateral.getByText('Dirección')).toBeInTheDocument()
    expect(lateral.getByRole('link', { name: 'Presentar este trámite' })).toHaveClass('lg:w-auto')
    expect(lateral.getByText('Si el trámite se deniega, el pago no se devuelve automáticamente.')).toBeInTheDocument()
    expect(lateral.queryByRole('list', { name: 'Requisitos' })).not.toBeInTheDocument()
    expect(screen.getByRole('list', { name: 'Requisitos' })).toBeInTheDocument()
  })

  it('T414: un trámite gratuito no avisa que el pago no se devuelve', async () => {
    mostrar({ [OBTENER]: () => Response.json({ ...TRAMITE, costo: '0.00' }) })

    expect(await screen.findByText('Gratuito')).toBeInTheDocument()
    expect(screen.queryByText(/el pago no se devuelve/)).not.toBeInTheDocument()
  })

  it('lista los requisitos y marca el condicional como «solo si presenta un apoderado»', async () => {
    mostrar()

    const requisitos = within(await screen.findByRole('list', { name: 'Requisitos' })).getAllByRole('listitem')
    expect(requisitos).toHaveLength(3)
    expect(requisitos[0]).toHaveTextContent('Constancia de vacante de la institución de destino')
    expect(requisitos[1]).toHaveTextContent('Declaración')
    expect(requisitos[2]).toHaveTextContent('Carta poder simple del padre o la madre')
    expect(requisitos[2]).toHaveTextContent('Solo si presenta un apoderado')
    expect(requisitos[0]).not.toHaveTextContent('Solo si presenta un apoderado')
  })

  it('marca «Opcional» solo en los requisitos que no son obligatorios (enmienda 6)', async () => {
    mostrar({
      [OBTENER]: () =>
        Response.json({ ...TRAMITE, requisitos: [TRAMITE.requisitos[0], { ...TRAMITE.requisitos[1], obligatorio: false }, TRAMITE.requisitos[2]] }),
    })

    const requisitos = within(await screen.findByRole('list', { name: 'Requisitos' })).getAllByRole('listitem')
    expect(requisitos[1]).toHaveTextContent('Opcional')
    expect(requisitos[0]).not.toHaveTextContent('Opcional')
    expect(requisitos[2]).not.toHaveTextContent('Opcional')
  })

  it('avisa que no se pide copia del DNI cuando ningún requisito lo menciona', async () => {
    mostrar()

    expect(await screen.findByText(/No se pide copia del DNI/)).toBeInTheDocument()
  })

  it.each([
    ['el texto', { texto: 'Copia del DNI del estudiante', nombreDocumento: 'Copia simple' }],
    ['el documento esperado', { texto: 'Documento de identidad del estudiante', nombreDocumento: 'D.N.I. del estudiante' }],
  ])('no muestra el aviso del DNI si un requisito lo menciona en %s (enmienda 6)', async (_donde, cambio) => {
    mostrar({
      [OBTENER]: () =>
        Response.json({ ...TRAMITE, requisitos: [{ ...TRAMITE.requisitos[0], ...cambio }, ...TRAMITE.requisitos.slice(1)] }),
    })

    await screen.findByRole('heading', { level: 1, name: 'Traslado' })
    expect(screen.queryByText(/No se pide copia del DNI/)).not.toBeInTheDocument()
  })

  it('un trámite que ya no está disponible lo dice y ofrece volver al catálogo', async () => {
    mostrar({ [OBTENER]: () => problema(404, 'no_encontrado') })

    expect(await screen.findByRole('heading', { name: 'Este trámite ya no está disponible' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Volver al catálogo' })).toHaveAttribute('href', '/tramites')
  })

  it('un fallo de carga muestra el error con un botón para reintentar', async () => {
    mostrar({ [OBTENER]: () => problema(500, 'error_interno') })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reintentar' })).toBeInTheDocument()
  })

  it('ofrece presentar el trámite: es el paso 1 de 4 de la presentación (T245)', async () => {
    mostrar()

    expect(await screen.findByRole('link', { name: 'Presentar este trámite' })).toHaveAttribute('href', `/tramites/${ID}/presentar`)
  })
})
