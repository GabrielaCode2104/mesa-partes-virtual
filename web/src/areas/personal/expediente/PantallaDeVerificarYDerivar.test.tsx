import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import {
  ADJUNTO_CARTA,
  ADJUNTO_SOLICITUD,
  AREAS,
  AREAS_CON_TESORERIA_SIN_PERSONAL,
  AREA_DIRECCION,
  AREA_MESA,
  AREA_SECRETARIA,
  AREA_TESORERIA,
  expedienteDeGestion,
  REQUISITO_CARTA,
  REQUISITO_SOLICITUD,
} from '../datosDePrueba'
import { PantallaDeVerificarYDerivar } from './PantallaDeVerificarYDerivar'

const OBTENER = 'GET /gestion/expedientes/e1'
const AREAS_DE_GESTION = 'GET /gestion/areas'
const DERIVAR = 'POST /gestion/expedientes/e1/verificar-y-derivar'

const RELACION = 'Relación con el estudiante verificada con los registros de la institución'

function mostrar(expediente: () => object = () => expedienteDeGestion(), respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [OBTENER]: () => Response.json(expediente()),
    [AREAS_DE_GESTION]: () => Response.json(AREAS),
    [DERIVAR]: () => Response.json(expedienteDeGestion({ estado: 'derivado', version: 2 })),
    ...respuestas,
  })
  renderizar(<PantallaDeVerificarYDerivar cliente={api.cliente} expedienteId="e1" />, { ruta: '/institucion/expedientes/e1/verificar' })
  return api
}

/** Marca «Conforme» o «No conforme» en la fila del requisito indicado. */
async function marcar(usuario: ReturnType<typeof userEvent.setup>, requisito: string, valor: 'Conforme' | 'No conforme') {
  await usuario.click(within(await screen.findByRole('group', { name: requisito })).getByRole('radio', { name: valor }))
}

async function marcarTodoConforme(usuario: ReturnType<typeof userEvent.setup>) {
  await marcar(usuario, 'Solicitud firmada', 'Conforme')
  await marcar(usuario, RELACION, 'Conforme')
}

/** Pantalla 57 (T292, FR-229, FR-235, FR-236, FR-238, FR-266): verificar los requisitos y derivar. */
describe('PantallaDeVerificarYDerivar (pantalla 57)', () => {
  it('mientras carga avisa con un estado ocupado', () => {
    mostrar(() => ({}), { [OBTENER]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true')
  })

  it('muestra el expediente y una fila de verificación por requisito, con la relación con el estudiante en una representación', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { level: 1, name: 'Verificar los requisitos y derivar' })).toBeInTheDocument()
    expect(screen.getByText('Expediente 2026-000007')).toBeInTheDocument()
    expect(screen.getByText('Constancia de estudios')).toBeInTheDocument()
    for (const requisito of ['Solicitud firmada', RELACION]) {
      const fila = within(screen.getByRole('group', { name: requisito }))
      expect(fila.getAllByRole('radio')).toHaveLength(2)
      expect(fila.getByRole('radio', { name: 'Conforme' })).not.toBeChecked()
      expect(fila.getByRole('radio', { name: 'No conforme' })).not.toBeChecked()
    }
  })

  it('en un trámite para sí mismo no hay fila de relación con el estudiante', async () => {
    mostrar(() => expedienteDeGestion({ requisitosAVerificar: [REQUISITO_SOLICITUD] }))

    await screen.findByRole('group', { name: 'Solicitud firmada' })
    expect(screen.queryByRole('group', { name: RELACION })).not.toBeInTheDocument()
  })

  it('cada requisito con documento lo deja a la vista con un enlace', async () => {
    mostrar(() =>
      expedienteDeGestion({
        requisitosAVerificar: [REQUISITO_SOLICITUD, REQUISITO_CARTA],
        adjuntos: [expedienteDeGestion().adjuntos[0], ADJUNTO_CARTA],
      }),
    )

    const solicitud = within(await screen.findByRole('group', { name: 'Solicitud firmada' }))
    expect(solicitud.getByRole('link', { name: 'Ver solicitud.pdf' }).getAttribute('href')).toMatch(/\/gestion\/expedientes\/e1\/documentos\/ad1\/contenido$/)
    const carta = within(screen.getByRole('group', { name: 'Carta poder simple' }))
    expect(carta.getByRole('link', { name: 'Ver carta-poder.pdf' }).getAttribute('href')).toMatch(/\/documentos\/ad2\/contenido$/)
  })

  it('con un documento corregido se verifica el vigente y el reemplazado queda aparte con su marca (T400)', async () => {
    const corregido = { ...ADJUNTO_SOLICITUD, id: 'ad9', rol: 'subsanacion', nombre: 'solicitud-firmada.pdf', subidoEn: '2026-12-02T15:00:00Z', reemplazado: false }
    mostrar(() => expedienteDeGestion({ adjuntos: [{ ...ADJUNTO_SOLICITUD, reemplazado: true }, corregido] }))

    const solicitud = within(await screen.findByRole('group', { name: 'Solicitud firmada' }))
    const enlaces = solicitud.getAllByRole('link')
    expect(enlaces[0]).toHaveAccessibleName('Ver solicitud-firmada.pdf')
    expect(enlaces[0]?.getAttribute('href')).toMatch(/\/documentos\/ad9\/contenido$/)
    expect(solicitud.getByText('Documento corregido en la subsanación')).toBeInTheDocument()
    const reemplazados = within(solicitud.getByRole('list', { name: 'Documentos reemplazados' }))
    expect(reemplazados.getByRole('link', { name: 'Ver solicitud.pdf' }).getAttribute('href')).toMatch(/\/documentos\/ad1\/contenido$/)
    expect(reemplazados.getByText('Reemplazado')).toBeInTheDocument()
  })

  it('sin documentos reemplazados no muestra la lista de reemplazados (T400)', async () => {
    mostrar()

    const solicitud = within(await screen.findByRole('group', { name: 'Solicitud firmada' }))
    expect(solicitud.getByRole('link', { name: 'Ver solicitud.pdf' })).toBeInTheDocument()
    expect(solicitud.queryByRole('list', { name: 'Documentos reemplazados' })).not.toBeInTheDocument()
    expect(solicitud.queryByText('Documento corregido en la subsanación')).not.toBeInTheDocument()
  })

  it('«Derivar a» ofrece las áreas de la institución y propone el siguiente paso de la ruta sugerida', async () => {
    mostrar()

    const destino = await screen.findByLabelText('Derivar a')
    expect(within(destino).getAllByRole('option').map((opcion) => opcion.textContent)).toEqual(['Dirección', 'Mesa de partes', 'Secretaría', 'Tesorería'])
    expect(destino).toHaveValue(AREA_SECRETARIA)
    expect(screen.getByText('Siguiente paso de la ruta sugerida.')).toBeInTheDocument()
    expect(screen.queryByLabelText('Motivo del desvío')).not.toBeInTheDocument()
  })

  // T517 (FR-328): una ruta cuyo primer paso no es el de mesa de partes ya lo tiene en curso; la primera derivación va a ese paso.
  const RUTA_QUE_EMPIEZA_EN_SECRETARIA = [
    { areaId: AREA_SECRETARIA, area: 'Secretaría', accion: 'revisar_visto_bueno', estado: 'actual' },
    { areaId: AREA_DIRECCION, area: 'Dirección', accion: 'aprobar_firmar', estado: 'pendiente' },
    { areaId: AREA_MESA, area: 'Mesa de partes', accion: 'notificar', estado: 'pendiente' },
  ]

  it('con una ruta que empieza en otra oficina «Derivar a» propone ese primer paso y no pide motivo', async () => {
    mostrar(() => expedienteDeGestion({ ruta: RUTA_QUE_EMPIEZA_EN_SECRETARIA }))

    const destino = await screen.findByLabelText('Derivar a')
    expect(destino).toHaveValue(AREA_SECRETARIA)
    expect(screen.getByText('Siguiente paso de la ruta sugerida.')).toBeInTheDocument()
    expect(screen.queryByLabelText('Motivo del desvío')).not.toBeInTheDocument()
    expect(screen.queryByText('Esta derivación se registrará como desvío de la ruta sugerida.')).not.toBeInTheDocument()
  })

  it('con una ruta que empieza en otra oficina derivar al primer paso envía ese destino sin motivo de desvío', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(() => expedienteDeGestion({ ruta: RUTA_QUE_EMPIEZA_EN_SECRETARIA }))
    await marcarTodoConforme(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Derivar el expediente' }))
    expect(await api.cuerpoDe(DERIVAR)).toMatchObject({ destino: { areaId: AREA_SECRETARIA } })
    expect(await api.cuerpoDe(DERIVAR)).not.toHaveProperty('motivoDesvio')
  })

  it('con una ruta que empieza en otra oficina elegir otra distinta del primer paso sigue siendo desvío', async () => {
    const usuario = userEvent.setup()
    mostrar(() => expedienteDeGestion({ ruta: RUTA_QUE_EMPIEZA_EN_SECRETARIA }))

    await usuario.selectOptions(await screen.findByLabelText('Derivar a'), AREA_TESORERIA)

    expect(screen.getByLabelText('Motivo del desvío')).toBeRequired()
    expect(screen.getByText('Esta derivación se registrará como desvío de la ruta sugerida.')).toBeInTheDocument()
  })

  it('elegir otra área pide el motivo del desvío y volver al paso sugerido lo quita', async () => {
    const usuario = userEvent.setup()
    mostrar()

    await usuario.selectOptions(await screen.findByLabelText('Derivar a'), AREA_TESORERIA)
    expect(screen.getByLabelText('Motivo del desvío')).toBeRequired()
    expect(screen.getByText('Esta derivación se registrará como desvío de la ruta sugerida.')).toBeInTheDocument()
    await usuario.selectOptions(screen.getByLabelText('Derivar a'), AREA_SECRETARIA)

    expect(screen.queryByLabelText('Motivo del desvío')).not.toBeInTheDocument()
    expect(screen.queryByText('Esta derivación se registrará como desvío de la ruta sugerida.')).not.toBeInTheDocument()
  })

  it('un área sin personal se marca, avisa al elegirla y no se envía (T402)', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(undefined, { [AREAS_DE_GESTION]: () => Response.json(AREAS_CON_TESORERIA_SIN_PERSONAL) })
    await marcarTodoConforme(usuario)

    expect(screen.getByRole('option', { name: 'Tesorería (sin personal)' })).toBeInTheDocument()
    expect(screen.getByRole('option', { name: 'Secretaría' })).toBeInTheDocument()
    await usuario.selectOptions(screen.getByLabelText('Derivar a'), AREA_TESORERIA)
    await usuario.type(screen.getByLabelText('Motivo del desvío'), 'Revisar la deuda primero.')

    expect(screen.getByText('Nadie atiende Tesorería en este momento. Elija otra área o pida al administrador que asigne a alguien.')).toBeInTheDocument()
    await usuario.click(screen.getByRole('button', { name: 'Derivar el expediente' }))
    expect(api.veces(DERIVAR)).toBe(0)
    expect(screen.getByLabelText('Derivar a')).toHaveFocus()
  })

  it('si el servidor responde que el área no tiene personal lo muestra sin pedir actualizar (T402)', async () => {
    const usuario = userEvent.setup()
    mostrar(undefined, { [DERIVAR]: () => problema(409, 'area_sin_personal') })
    await marcarTodoConforme(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Derivar el expediente' }))

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('Nadie atiende esa área en este momento. Elija otra área o pida al administrador que asigne a alguien.')
    expect(within(alerta).queryByRole('button', { name: 'Actualizar' })).not.toBeInTheDocument()
  })

  it('la indicación y el motivo del desvío admiten como máximo 500 caracteres', async () => {
    const usuario = userEvent.setup()
    mostrar()

    expect(await screen.findByLabelText('Indicación para el área (opcional)')).toHaveAttribute('maxlength', '500')
    await usuario.selectOptions(screen.getByLabelText('Derivar a'), AREA_TESORERIA)
    expect(screen.getByLabelText('Motivo del desvío')).toHaveAttribute('maxlength', '500')
  })

  it('con todo conforme deriva al paso sugerido con la indicación y la versión que vio la persona', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await marcarTodoConforme(usuario)

    await usuario.type(screen.getByLabelText('Indicación para el área (opcional)'), 'Atender con prioridad.')
    await usuario.click(screen.getByRole('button', { name: 'Derivar el expediente' }))

    expect(await api.cuerpoDe(DERIVAR)).toEqual({
      versionEsperada: 1,
      verificaciones: [
        { clave: 'r1', conforme: true },
        { clave: 'relacion_estudiante', conforme: true },
      ],
      destino: { areaId: AREA_SECRETARIA },
      indicacion: 'Atender con prioridad.',
    })
  })

  it('sin indicación no la envía', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await marcarTodoConforme(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Derivar el expediente' }))

    expect(await api.cuerpoDe(DERIVAR)).not.toHaveProperty('indicacion')
    expect(await api.cuerpoDe(DERIVAR)).not.toHaveProperty('motivoDesvio')
  })

  it('un desvío envía el área elegida con su motivo', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await marcarTodoConforme(usuario)

    await usuario.selectOptions(screen.getByLabelText('Derivar a'), AREA_TESORERIA)
    await usuario.type(screen.getByLabelText('Motivo del desvío'), 'El trámite lleva un cobro pendiente.')
    await usuario.click(screen.getByRole('button', { name: 'Derivar el expediente' }))

    const cuerpo = await api.cuerpoDe(DERIVAR)
    expect(cuerpo).toMatchObject({ destino: { areaId: AREA_TESORERIA }, motivoDesvio: 'El trámite lleva un cobro pendiente.' })
  })

  it('un desvío sin motivo no envía nada y deja el foco en el campo con el mensaje (RNF-16)', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await marcarTodoConforme(usuario)
    await usuario.selectOptions(screen.getByLabelText('Derivar a'), AREA_TESORERIA)

    await usuario.click(screen.getByRole('button', { name: 'Derivar el expediente' }))

    const campo = screen.getByLabelText('Motivo del desvío')
    expect(campo).toHaveFocus()
    expect(campo).toHaveAccessibleDescription('Escriba el motivo del desvío con al menos 3 letras.')
    expect(api.veces(DERIVAR)).toBe(0)
  })

  it('si falta marcar un requisito dice cuál, no envía nada y lleva el foco a esa fila', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await marcar(usuario, RELACION, 'Conforme')

    await usuario.click(screen.getByRole('button', { name: 'Derivar el expediente' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Falta marcar el requisito «Solicitud firmada».')
    expect(within(screen.getByRole('group', { name: 'Solicitud firmada' })).getByRole('radio', { name: 'Conforme' })).toHaveFocus()
    expect(api.veces(DERIVAR)).toBe(0)
  })

  it('con un requisito no conforme no deja derivar y lleva a observar con ese requisito preseleccionado', async () => {
    const usuario = userEvent.setup()
    mostrar()
    await marcar(usuario, 'Solicitud firmada', 'No conforme')
    await marcar(usuario, RELACION, 'Conforme')

    expect(screen.getByRole('button', { name: 'Derivar el expediente' })).toBeDisabled()
    expect(screen.getByText('Hay requisitos no conformes. No se puede derivar el expediente. Obsérvelo para que el administrado los corrija.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Observar con los requisitos no conformes' })).toHaveAttribute(
      'href',
      '/institucion/expedientes/e1/observar?requisito=r1',
    )
  })

  it('la relación con el estudiante no conforme se observa como cualquier otro requisito', async () => {
    const usuario = userEvent.setup()
    mostrar()
    await marcar(usuario, 'Solicitud firmada', 'No conforme')
    await marcar(usuario, RELACION, 'No conforme')

    expect(screen.getByRole('link', { name: 'Observar con los requisitos no conformes' })).toHaveAttribute(
      'href',
      '/institucion/expedientes/e1/observar?requisito=r1&requisito=relacion_estudiante',
    )
  })

  it('al volver a marcar conforme se puede derivar otra vez', async () => {
    const usuario = userEvent.setup()
    mostrar()
    await marcar(usuario, 'Solicitud firmada', 'No conforme')
    await marcar(usuario, RELACION, 'Conforme')
    await marcar(usuario, 'Solicitud firmada', 'Conforme')

    expect(screen.getByRole('button', { name: 'Derivar el expediente' })).toBeEnabled()
    expect(screen.queryByRole('link', { name: 'Observar con los requisitos no conformes' })).not.toBeInTheDocument()
  })

  it('mientras envía deshabilita el botón para que un doble clic no derive dos veces', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(undefined, { [DERIVAR]: () => new Promise<Response>(() => undefined) })
    await marcarTodoConforme(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Derivar el expediente' }))

    expect(await screen.findByRole('button', { name: 'Derivando…' })).toBeDisabled()
    expect(api.veces(DERIVAR)).toBe(1)
  })

  it('si otra persona cambió el expediente muestra el mensaje con el foco y «Actualizar» vuelve a cargarlo', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(undefined, { [DERIVAR]: () => problema(409, 'conflicto_de_estado') })
    await marcarTodoConforme(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Derivar el expediente' }))

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('Otra persona cambió este expediente mientras usted lo revisaba.')
    expect(alerta).toHaveFocus()
    await usuario.click(screen.getByRole('button', { name: 'Actualizar' }))
    await screen.findByRole('group', { name: 'Solicitud firmada' })
    expect(api.veces(OBTENER)).toBe(2)
  })

  it('si el servidor dice que falta un requisito lo muestra', async () => {
    const usuario = userEvent.setup()
    mostrar(undefined, { [DERIVAR]: () => problema(422, 'requisito_faltante') })
    await marcarTodoConforme(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Derivar el expediente' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Falta adjuntar un documento obligatorio.')
  })

  it('un expediente que ya no está en revisión lo dice y no ofrece verificar', async () => {
    mostrar(() => expedienteDeGestion({ estado: 'derivado', version: 2, accionesPermitidas: [] }))

    expect(await screen.findByRole('heading', { name: 'Este expediente ya no está en revisión' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ver el expediente' })).toHaveAttribute('href', '/institucion/expedientes/e1')
    expect(screen.queryByRole('button', { name: 'Derivar el expediente' })).not.toBeInTheDocument()
  })

  it('el expediente propio queda bloqueado', async () => {
    mostrar(undefined, { [OBTENER]: () => problema(403, 'expediente_propio') })

    expect(await screen.findByRole('heading', { level: 1, name: 'No puede gestionar este expediente' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Volver a la bandeja' })).toHaveAttribute('href', '/institucion/bandeja')
    expect(screen.queryByRole('button', { name: 'Derivar el expediente' })).not.toBeInTheDocument()
  })

  it('un expediente inexistente se informa sin detalles', async () => {
    mostrar(undefined, { [OBTENER]: () => problema(404, 'no_encontrado') })

    expect(await screen.findByRole('heading', { name: 'No encontramos este expediente' })).toBeInTheDocument()
  })

  it('si falla la carga ofrece reintentar', async () => {
    mostrar(undefined, { [OBTENER]: () => problema(500, 'desconocido') })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Reintentar|Intentar de nuevo/ })).toBeInTheDocument()
  })
})
