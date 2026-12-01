import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeTramites } from './PantallaDeTramites'

const LISTAR = 'GET /admin/tramites'
const HORARIO = 'GET /admin/horario'
const SEMILLA = 'POST /admin/tramites/semilla'
const ID_ACTIVO = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b61'
const ID_INACTIVO = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b62'
const ACTIVAR = `POST /admin/tramites/${ID_INACTIVO}/activar`
const DESACTIVAR = `POST /admin/tramites/${ID_ACTIVO}/desactivar`

const AREA = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b70'
const TRAMITES = [
  { id: ID_ACTIVO, nombre: 'Constancia de estudios', descripcion: 'x', costo: '15.00', plazoDiasHabiles: 3, areaId: AREA, areaNombre: 'Secretaría', activo: true, version: 2, requisitos: [], ruta: [] },
  { id: ID_INACTIVO, nombre: 'Traslado', descripcion: 'x', costo: '0.00', plazoDiasHabiles: 7, areaId: AREA, areaNombre: 'Dirección', activo: false, version: 1, requisitos: [], ruta: [] },
]
const CON_HORARIO = { tramos: [{ diaSemana: 1, horaApertura: '08:00', horaCierre: '13:00' }] }

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [LISTAR]: () => Response.json({ tramites: TRAMITES }),
    [HORARIO]: () => Response.json(CON_HORARIO),
    [ACTIVAR]: () => Response.json({ ...TRAMITES[1], activo: true }),
    [DESACTIVAR]: () => Response.json({ ...TRAMITES[0], activo: false }),
    [SEMILLA]: () => Response.json({ tramitesCreados: 5, horarioDeDemostracionCreado: true }),
    ...respuestas,
  })
  renderizar(<PantallaDeTramites cliente={api.cliente} rotulo="TUPA" />, { ruta: '/institucion/tramites' })
  return api
}

/** Pantalla 49 (T223, FR-201, FR-205, FR-206, FR-260, RNF-16): lista de trámites de la administración. */
describe('PantallaDeTramites', () => {
  it('mientras carga avisa con un estado ocupado', () => {
    mostrar({ [LISTAR]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true')
  })

  it('lista los trámites con su estado en texto, costo y plazo, y el rótulo en el título', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { name: /Trámites \(TUPA\)/ })).toBeInTheDocument()
    const filas = within(await screen.findByRole('table')).getAllByRole('row').slice(1)
    expect(filas).toHaveLength(2)
    expect(within(filas[0]!).getByText('ACTIVO')).toBeInTheDocument()
    expect(within(filas[0]!).getByText('S/ 15.00')).toBeInTheDocument()
    expect(within(filas[0]!).getByText('3 días hábiles')).toBeInTheDocument()
    expect(within(filas[1]!).getByText('INACTIVO')).toBeInTheDocument()
    expect(within(filas[1]!).getByText('Gratuito')).toBeInTheDocument()
  })

  it('cada trámite se puede editar con un enlace al formulario', async () => {
    mostrar()

    const enlace = await screen.findByRole('link', { name: 'Editar el trámite Traslado' })

    expect(enlace).toHaveAttribute('href', `/institucion/tramites/${ID_INACTIVO}`)
  })

  it('activa un trámite inactivo, lo anuncia y vuelve a pedir la lista', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.click(await screen.findByRole('button', { name: 'Activar el trámite Traslado' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Trámite «Traslado» activado.')
    await waitFor(() => expect(api.veces(LISTAR)).toBe(2))
  })

  it('desactiva un trámite activo y lo anuncia', async () => {
    const usuario = userEvent.setup()
    mostrar()

    await usuario.click(await screen.findByRole('button', { name: 'Desactivar el trámite Constancia de estudios' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Trámite «Constancia de estudios» desactivado.')
  })

  it('sin horario avisa cómo configurarlo y no deja activar ningún trámite', async () => {
    mostrar({ [HORARIO]: () => Response.json({ tramos: [] }) })

    expect(await screen.findByText(/Los plazos se cuentan con el horario de atención/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Configurar el horario de atención' })).toHaveAttribute('href', '/institucion/horario')
    expect(await screen.findByRole('button', { name: 'Activar el trámite Traslado' })).toBeDisabled()
  })

  it('si el servidor rechaza activar por falta de horario muestra el mensaje claro', async () => {
    const usuario = userEvent.setup()
    mostrar({ [ACTIVAR]: () => problema(409, 'horario_requerido') })

    await usuario.click(await screen.findByRole('button', { name: 'Activar el trámite Traslado' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(/horario de atención/i)
  })

  it('sin trámites ofrece cargar el TUPA de ejemplo y cuenta lo que creó', async () => {
    const usuario = userEvent.setup()
    let cargado = false
    const api = mostrar({
      [LISTAR]: () => Response.json({ tramites: cargado ? TRAMITES : [] }),
      [SEMILLA]: () => {
        cargado = true
        return Response.json({ tramitesCreados: 5, horarioDeDemostracionCreado: true })
      },
    })

    expect(await screen.findByText('Aún no hay trámites')).toBeInTheDocument()
    await usuario.click(screen.getByRole('button', { name: 'Cargar TUPA de ejemplo' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Se crearon 5 trámites de ejemplo y un horario de demostración.')
    await waitFor(() => expect(api.veces(LISTAR)).toBe(2))
  })

  it('un fallo de carga muestra el error con un botón para reintentar', async () => {
    mostrar({ [LISTAR]: () => problema(500, 'error_interno') })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reintentar' })).toBeInTheDocument()
  })
})
