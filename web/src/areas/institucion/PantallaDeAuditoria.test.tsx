import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { components } from '../../api/esquema'
import { problema, renderizar, simularApi } from '../../pruebas/ayudas'
import { PantallaDeAuditoria } from './PantallaDeAuditoria'

type Pagina = components['schemas']['PaginaAuditoria']

const AUDITORIA = 'GET /admin/auditoria'

function pagina(numero: number, total = 4): Pagina {
  return {
    pagina: numero,
    totalPaginas: total,
    eventos: [
      {
        id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b80',
        ocurrioEn: '2026-11-26T14:42:00Z',
        accion: 'segundo_factor.restablecido_por_administrador',
        actorRol: 'administrador_institucion',
        entidadTipo: 'usuario',
        entidadId: '7c1e9b20-7c1d-7a35-9d2b-3f6a1c8e5b80',
        resultado: 'correcto',
      },
      {
        id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b81',
        ocurrioEn: '2026-11-26T14:15:00Z',
        accion: 'personal.invitacion_rechazada',
        entidadTipo: 'invitacion',
        entidadId: 'a41f0000-7c1d-7a35-9d2b-3f6a1c8e5b81',
        resultado: 'rechazado',
        motivo: 'invitacion_no_corresponde',
      },
      { id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b82', ocurrioEn: '2026-11-25T21:08:00Z', accion: 'accion.futura', resultado: 'correcto' },
    ],
  }
}

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({ [AUDITORIA]: () => Response.json(pagina(1)), ...respuestas })
  renderizar(<PantallaDeAuditoria cliente={api.cliente} />, { ruta: '/institucion/auditoria' })
  return api
}

function consultaDe(api: ReturnType<typeof simularApi>, indice = 0) {
  return new URL(api.solicitudDe(AUDITORIA, indice).url).searchParams
}

type EventoDeAuditoria = Pagina['eventos'][number]

function conEventos(...eventos: EventoDeAuditoria[]): Pagina {
  return { pagina: 1, totalPaginas: 1, eventos }
}

function evento(extra: Partial<EventoDeAuditoria>): EventoDeAuditoria {
  return { id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b90', ocurrioEn: '2026-11-26T14:42:00Z', accion: 'sesion.iniciada', resultado: 'correcto', ...extra }
}

/** T178 (RNF-16, escenario 21, pantalla 28 versión 30): motivo en texto claro y entidad sin identificador. */
describe('PantallaDeAuditoria legible', () => {
  it.each([
    ['segundo_factor', 'Verificado con segundo factor'],
    ['recuperacion', 'Ingreso con un código de recuperación'],
    ['credenciales_invalidas', 'Contraseña o DNI incorrectos'],
    ['cuenta_bloqueada', 'Cuenta bloqueada temporalmente'],
    ['intentos_agotados', 'Se agotaron los intentos del código'],
    ['personal_de_baja', 'La persona está de baja'],
    ['ultimo_administrador', 'La institución no puede quedarse sin administrador'],
    ['no_puede_actuar_sobre_si_mismo', 'El administrador no puede actuar sobre su propia cuenta'],
    ['invitacion_no_corresponde', 'La invitación no corresponde a esta cuenta'],
    ['desactivado_por_la_persona', 'Desactivado por la propia persona'],
    ['reenvio_invitacion_administrador', 'Reenvío de la invitación del administrador'],
    ['logotipo', 'Cambio del logotipo'],
  ])('el motivo %s se muestra como «%s»', async (codigo, texto) => {
    mostrar({ [AUDITORIA]: () => Response.json(conEventos(evento({ motivo: codigo }))) })

    const fila = within(await screen.findByRole('table')).getAllByRole('row')[1]!
    expect(within(fila).getByText(texto)).toBeInTheDocument()
    expect(fila).not.toHaveTextContent('_')
  })

  it('la fecha y la hora del evento se escriben dd/mm/aaaa y en la hora de Lima (RNF-29 b)', async () => {
    mostrar({ [AUDITORIA]: () => Response.json(conEventos(evento({ ocurrioEn: '2026-11-26T14:42:00Z' }))) })

    const fila = within(await screen.findByRole('table')).getAllByRole('row')[1]!
    expect(within(fila).getByText('26/11/2026 a las 9:42 a. m.')).toBeInTheDocument()
  })

  it('un motivo que la pantalla no conoce nunca se muestra con guiones bajos', async () => {
    mostrar({ [AUDITORIA]: () => Response.json(conEventos(evento({ motivo: 'motivo_nuevo_del_servidor' }))) })

    const fila = within(await screen.findByRole('table')).getAllByRole('row')[1]!
    expect(within(fila).getByText('Motivo nuevo del servidor')).toBeInTheDocument()
    expect(fila).not.toHaveTextContent('_')
  })

  it('un motivo escrito como texto libre (una referencia) se muestra tal cual', async () => {
    mostrar({ [AUDITORIA]: () => Response.json(conEventos(evento({ motivo: 'Solicitud 2026-114' }))) })

    expect(await screen.findByText('Solicitud 2026-114')).toBeInTheDocument()
  })

  const ID = '7c1e9b20-7c1d-7a35-9d2b-3f6a1c8e5b80'

  it('la entidad de la cuenta que consulta se muestra como «Usted»', async () => {
    mostrar({ [AUDITORIA]: () => Response.json(conEventos(evento({ entidadTipo: 'usuario', entidadId: ID, entidadEsUsted: true, entidadNombre: 'Rosa Quispe' }))) })

    const fila = within(await screen.findByRole('table')).getAllByRole('row')[1]!
    expect(within(fila).getByText('Usted')).toBeInTheDocument()
    expect(fila).not.toHaveTextContent('Rosa Quispe')
  })

  it('la entidad con nombre muestra el tipo y el nombre de la persona o del área', async () => {
    mostrar({
      [AUDITORIA]: () =>
        Response.json(
          conEventos(
            evento({ id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b91', entidadTipo: 'usuario', entidadId: ID, entidadNombre: 'Lucía Ayala Pariona' }),
            evento({ id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b92', entidadTipo: 'area', entidadId: ID, entidadNombre: 'Secretaría Académica' }),
          ),
        ),
    })

    const filas = within(await screen.findByRole('table')).getAllByRole('row').slice(1)
    expect(within(filas[0]!).getByText('Usuario · Lucía Ayala Pariona')).toBeInTheDocument()
    expect(within(filas[1]!).getByText('Área · Secretaría Académica')).toBeInTheDocument()
  })

  it('si no se puede resolver el nombre muestra solo el tipo de entidad, nunca el identificador', async () => {
    mostrar({ [AUDITORIA]: () => Response.json(conEventos(evento({ entidadTipo: 'usuario', entidadId: ID, entidadNombre: null, entidadEsUsted: false }))) })

    const fila = within(await screen.findByRole('table')).getAllByRole('row')[1]!
    expect(within(fila).getByText('Usuario')).toBeInTheDocument()
    expect(fila).not.toHaveTextContent('7c1e')
    expect(fila).not.toHaveTextContent('…')
  })

  it('ninguna fila de la auditoría muestra un identificador, ni con tipos que la pantalla no conoce', async () => {
    mostrar({
      [AUDITORIA]: () =>
        Response.json(conEventos(evento({ entidadTipo: 'tipo_nuevo', entidadId: ID }), evento({ id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b93', entidadTipo: 'invitacion', entidadId: ID }))),
    })

    const tabla = await screen.findByRole('table')
    expect(tabla).not.toHaveTextContent(/7c1e|[0-9a-f]{8}-/)
    expect(within(tabla).getByText('Tipo nuevo')).toBeInTheDocument()
  })
})

/** Pantalla 28 (T126, FR-036): auditoría de la institución con filtros y paginación, sin datos personales. */
describe('PantallaDeAuditoria', () => {
  it('muestra los eventos con la acción en español, el sello del resultado y el motivo', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { name: 'Auditoría' })).toBeInTheDocument()
    const filas = within(await screen.findByRole('table')).getAllByRole('row').slice(1)
    expect(within(filas[0]!).getByText('Restablecimiento del segundo factor')).toBeInTheDocument()
    expect(within(filas[0]!).getByText('Administrador de la institución')).toBeInTheDocument()
    expect(within(filas[0]!).getByText('Usuario')).toBeInTheDocument()
    expect(within(filas[0]!).getByText('CORRECTO')).toBeInTheDocument()
    expect(within(filas[1]!).getByText('Rechazo de invitación')).toBeInTheDocument()
    expect(within(filas[1]!).getByText('RECHAZADO')).toBeInTheDocument()
    expect(within(filas[1]!).getByText('La invitación no corresponde a esta cuenta')).toBeInTheDocument()
    // Una acción que la pantalla no conoce se muestra con su código, sin ocultar el evento.
    expect(within(filas[2]!).getByText('accion.futura')).toBeInTheDocument()
    expect(within(filas[2]!).getByText('Sin sesión')).toBeInTheDocument()
  })

  it('la primera consulta pide la página 1 sin filtros', async () => {
    const api = mostrar()
    await screen.findByRole('table')

    expect(consultaDe(api).get('pagina')).toBe('1')
    expect(consultaDe(api).has('accion')).toBe(false)
    expect(consultaDe(api).has('desde')).toBe(false)
  })

  it('Filtrar envía la acción y las fechas, y vuelve a la página 1', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await screen.findByRole('table')

    await usuario.selectOptions(screen.getByLabelText('Acción'), 'Restablecimiento del segundo factor')
    fireEvent.change(screen.getByLabelText('Desde'), { target: { value: '2026-11-01T00:00' } })
    fireEvent.change(screen.getByLabelText('Hasta'), { target: { value: '2026-11-26T23:59' } })
    await usuario.click(screen.getByRole('button', { name: 'Filtrar' }))

    await waitFor(() => expect(api.veces(AUDITORIA)).toBe(2))
    const consulta = consultaDe(api, 1)
    expect(consulta.get('accion')).toBe('segundo_factor.restablecido_por_administrador')
    expect(consulta.get('desde')).toBe(new Date('2026-11-01T00:00').toISOString())
    expect(consulta.get('hasta')).toBe(new Date('2026-11-26T23:59').toISOString())
    expect(consulta.get('pagina')).toBe('1')
  })

  it('pagina: Anterior está deshabilitado en la primera y Siguiente pide la página 2', async () => {
    const usuario = userEvent.setup()
    const api = mostrar({ [AUDITORIA]: () => Response.json(pagina(1)) })
    expect(await screen.findByText('Página 1 de 4')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Anterior' })).toBeDisabled()

    await usuario.click(screen.getByRole('button', { name: 'Siguiente' }))

    await waitFor(() => expect(api.veces(AUDITORIA)).toBe(2))
    expect(consultaDe(api, 1).get('pagina')).toBe('2')
  })

  it('en la última página Siguiente está deshabilitado', async () => {
    mostrar({ [AUDITORIA]: () => Response.json(pagina(4)) })

    expect(await screen.findByText('Página 4 de 4')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Siguiente' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Anterior' })).toBeEnabled()
  })

  it('sin eventos explica cómo ampliar la búsqueda', async () => {
    mostrar({ [AUDITORIA]: () => Response.json({ pagina: 1, totalPaginas: 0, eventos: [] }) })

    expect(await screen.findByText('No hay eventos con estos filtros')).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('si falla, avisa y permite reintentar', async () => {
    const usuario = userEvent.setup()
    let intentos = 0
    const api = mostrar({ [AUDITORIA]: () => (++intentos === 1 ? problema(500, 'error') : Response.json(pagina(1))) })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    await usuario.click(screen.getByRole('button', { name: 'Reintentar' }))

    expect(await screen.findByRole('table')).toBeInTheDocument()
    expect(api.veces(AUDITORIA)).toBe(2)
  })

  /** La API entrega `null` (no omite el campo) en los eventos del sistema, de la plataforma o sin sesión (P079, T162). */
  it('muestra sin fallar los eventos con campos opcionales en null', async () => {
    const nulos = { actorRol: null, entidadTipo: null, entidadId: null, motivo: null } as const
    mostrar({
      [AUDITORIA]: () =>
        Response.json({
          pagina: 1,
          totalPaginas: 1,
          eventos: [
            { id: 'e1', ocurrioEn: '2026-11-26T14:42:00Z', accion: 'accion.futura', resultado: 'correcto', ...nulos },
            { id: 'e2', ocurrioEn: '2026-11-26T14:40:00Z', accion: 'accion.futura', resultado: 'rechazado', ...nulos, entidadTipo: 'usuario' },
            {
              id: 'e3',
              ocurrioEn: '2026-11-26T14:30:00Z',
              accion: 'accion.futura',
              resultado: 'correcto',
              ...nulos,
              entidadTipo: 'dia_inhabil',
              entidadId: '7c1e9b20-7c1d-7a35-9d2b-3f6a1c8e5b80',
            },
          ],
        } satisfies Record<string, unknown>),
    })

    const filas = within(await screen.findByRole('table')).getAllByRole('row').slice(1)
    expect(filas).toHaveLength(3)
    // Todo en null: sin rol del actor, sin entidad y sin motivo.
    expect(within(filas[0]!).getByText('Sin sesión')).toBeInTheDocument()
    expect(within(filas[0]!).getAllByText('—')).toHaveLength(2)
    // Con solo el tipo de la entidad, se muestra el tipo sin identificador.
    expect(within(filas[1]!).getByText('Usuario')).toBeInTheDocument()
    // Con un identificador pero sin nombre (T178): solo el tipo, nunca el identificador.
    expect(within(filas[2]!).getByText('Día inhábil')).toBeInTheDocument()
    expect(filas[2]!).not.toHaveTextContent('7c1e')
  })

  it('anuncia la carga mientras espera', async () => {
    mostrar({ [AUDITORIA]: () => new Promise<Response>(() => undefined) })

    expect(await screen.findByRole('status', { name: 'Cargando eventos de auditoría' })).toBeInTheDocument()
  })
})
