import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { ErrorDeApi } from '../../../api/errores'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import {
  ADJUNTO_CARTA,
  ADJUNTO_RESPUESTA,
  ADJUNTO_SOLICITUD,
  expedienteDeGestion,
  expedienteDerivado,
  expedienteNotificado,
  expedienteObservado,
  expedienteParaNotificar,
  expedienteResuelto,
  rutaDeGestion,
} from '../datosDePrueba'
import { PantallaDeExpedienteDeGestion, type SubirRespuesta } from './PantallaDeExpedienteDeGestion'

const OBTENER = 'GET /gestion/expedientes/e1'
const TOMAR = 'POST /gestion/expedientes/e1/tomar'
const DEVOLVER = 'POST /gestion/expedientes/e1/devolver'
const ENVIAR = 'POST /gestion/expedientes/e1/enviar-a-aprobacion'
const ARCHIVAR = 'POST /gestion/expedientes/e1/archivar'

function mostrar(expediente: () => object, respuestas: Parameters<typeof simularApi>[0] = {}, subirRespuesta: SubirRespuesta = vi.fn()) {
  const api = simularApi({ [OBTENER]: () => Response.json(expediente()), ...respuestas })
  renderizar(<PantallaDeExpedienteDeGestion cliente={api.cliente} expedienteId="e1" subirRespuesta={subirRespuesta} />, {
    ruta: '/institucion/expedientes/e1',
  })
  return api
}

function pdf(nombre = 'respuesta.pdf') {
  return new File([new Uint8Array(1024)], nombre, { type: 'application/pdf' })
}

const EN_ATENCION = (cambios: Record<string, unknown> = {}) =>
  // T499: la respuesta y «Enviar a aprobación» son del paso «Aprobar y firmar» (el de Dirección en la ruta de prueba).
  expedienteDerivado({
    estado: 'en_atencion',
    version: 3,
    ruta: rutaDeGestion(2),
    accionesPermitidas: ['devolver', 'enviar_a_aprobacion', 'derivar'],
    ...cambios,
  })

/** Pantalla 55 (T292, FR-228 a FR-240, FR-243, FR-266): expediente y hoja de ruta con acciones según el rol y el estado. */
describe('PantallaDeExpedienteDeGestion (pantalla 55)', () => {
  it('mientras carga avisa con un estado ocupado', () => {
    mostrar(() => ({}), { [OBTENER]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true')
  })

  it('muestra el número, el trámite, el estado y a la persona que presentó y al estudiante, con el DNI oculto', async () => {
    mostrar(() => expedienteDeGestion())

    expect(await screen.findByRole('heading', { level: 1, name: 'Expediente 2026-000007' })).toBeInTheDocument()
    expect(screen.getByText('Constancia de estudios')).toBeInTheDocument()
    expect(screen.getByText('En revisión')).toBeInTheDocument()
    const solicitante = within(screen.getByRole('group', { name: 'Solicitante' }))
    expect(solicitante.getByText('Rosa Mendoza')).toBeInTheDocument()
    expect(solicitante.getByText('DNI 4•••••56')).toBeInTheDocument()
    const estudiante = within(screen.getByRole('group', { name: 'Estudiante' }))
    expect(estudiante.getByText('Luis Quispe Ramos')).toBeInTheDocument()
    expect(estudiante.getByText('DNI 7•••••21')).toBeInTheDocument()
    expect(estudiante.getByText('5.º de secundaria')).toBeInTheDocument()
    expect(estudiante.getByText('Madre')).toBeInTheDocument()
  })

  it('una respuesta como la real, con los campos ausentes en null, se muestra sin error ni sección de observación (T396)', async () => {
    const real = expedienteDeGestion()
    mostrar(() => ({
      ...real,
      observacion: null,
      diasHabilesRestantes: null,
      firma: null,
      beneficiario: { ...real.beneficiario, gradoOAnioEgreso: null },
      movimientos: [{ ...real.movimientos[0], desde: null, hacia: null, comentario: null, estadoAnterior: null, esDesvio: null }],
      requisitosAVerificar: [{ ...real.requisitosAVerificar[0], nombreDocumento: null }],
    }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Expediente 2026-000007' })).toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Observación vigente' })).not.toBeInTheDocument()
    const hoja = within(screen.getByRole('list', { name: 'Hoja de ruta' }))
    expect(hoja.getAllByRole('listitem')).toHaveLength(1)
    expect(hoja.queryByText(/^De /)).not.toBeInTheDocument()
  })

  it('la lista de documentos marca el reemplazado y no el vigente (T400)', async () => {
    const corregido = { ...ADJUNTO_SOLICITUD, id: 'ad9', rol: 'subsanacion', nombre: 'solicitud-firmada.pdf', reemplazado: false }
    mostrar(() => expedienteDeGestion({ adjuntos: [{ ...ADJUNTO_SOLICITUD, reemplazado: true }, corregido] }))

    const documentos = within(await screen.findByRole('region', { name: 'Documentos' }))
    const filas = documentos.getAllByRole('listitem')
    expect(within(filas[0]!).getByRole('link', { name: 'solicitud.pdf' })).toBeInTheDocument()
    expect(within(filas[0]!).getByText('Reemplazado')).toBeInTheDocument()
    expect(within(filas[1]!).getByRole('link', { name: 'solicitud-firmada.pdf' })).toBeInTheDocument()
    expect(within(filas[1]!).queryByText('Reemplazado')).not.toBeInTheDocument()
  })

  it('en la hoja de ruta «Observado» muestra los requisitos y «Subsanado» los documentos (T400)', async () => {
    const corregido = { ...ADJUNTO_SOLICITUD, id: 'ad9', rol: 'subsanacion', nombre: 'solicitud-firmada.pdf', reemplazado: false }
    const base = expedienteDeGestion()
    mostrar(() => ({
      ...base,
      adjuntos: [{ ...ADJUNTO_SOLICITUD, reemplazado: true }, corregido],
      movimientos: [
        ...base.movimientos,
        { secuencia: 2, accion: 'observado', creadoEn: '2026-12-01T16:20:00Z', actor: 'Carmen Soto, Mesa de partes', estadoNuevo: 'observado', requisitosObservados: ['Solicitud firmada'] },
        { secuencia: 3, accion: 'subsanado', creadoEn: '2026-12-02T15:00:00Z', actor: 'Rosa Mendoza, Administrado', estadoNuevo: 'en_revision', adjuntos: ['ad9'] },
      ],
    }))

    const hoja = within(await screen.findByRole('list', { name: 'Hoja de ruta' }))
    const [, observado, subsanado] = hoja.getAllByRole('listitem', { name: undefined }).filter((item) => item.parentElement?.getAttribute('aria-label') === 'Hoja de ruta')
    const requisitos = within(within(observado!).getByRole('list', { name: 'Requisitos observados' }))
    expect(requisitos.getAllByRole('listitem').map((item) => item.textContent)).toEqual(['Solicitud firmada'])
    const documentos = within(within(subsanado!).getByRole('list', { name: 'Documentos de la subsanación' }))
    // T498 (FR-308): los documentos del personal se abren por la ruta de gestión.
    expect(documentos.getByRole('link', { name: 'solicitud-firmada.pdf' }).getAttribute('href')).toMatch(
      /\/gestion\/expedientes\/e1\/documentos\/ad9\/contenido$/,
    )
  })

  it('un trámite propio lo dice en lugar de repetir a la persona', async () => {
    mostrar(() => expedienteDeGestion({ beneficiario: { nombres: 'Rosa Mendoza', dniOculto: '4•••••56', situacion: 'exalumno', gradoOAnioEgreso: '2019', relacion: 'propio' } }))

    const estudiante = within(await screen.findByRole('group', { name: 'Estudiante' }))
    expect(estudiante.getByText('Trámite propio')).toBeInTheDocument()
  })

  it('con el plazo en curso dice cuándo vence', async () => {
    mostrar(() => expedienteDeGestion())
    expect(await screen.findByText('Plazo de atención hasta el 07/12/2026')).toBeInTheDocument()
  })

  it('con el plazo suspendido lo dice con los días hábiles que le quedan', async () => {
    mostrar(() => expedienteObservado(false))

    expect(await screen.findByText('El plazo está suspendido. Quedan 4 días hábiles.')).toBeInTheDocument()
    expect(screen.queryByText(/Plazo de atención hasta/)).not.toBeInTheDocument()
  })

  it('dibuja la ruta sugerida como lista ordenada y marca el paso actual', async () => {
    mostrar(() => expedienteDerivado())

    const lista = await screen.findByRole('list', { name: 'Ruta sugerida' })
    expect(lista.tagName).toBe('OL')
    const pasos = within(lista).getAllByRole('listitem')
    expect(pasos.map((paso) => paso.textContent)).toEqual([
      expect.stringContaining('Mesa de partes'),
      expect.stringContaining('Secretaría'),
      expect.stringContaining('Dirección'),
    ])
    expect(within(pasos[0]!).getByText('Completado')).toBeInTheDocument() // T492 (FR-314)
    expect(within(pasos[1]!).getByText('En curso')).toBeInTheDocument()
    expect(within(pasos[2]!).getByText('Pendiente')).toBeInTheDocument()
    expect(pasos[1]).toHaveAttribute('aria-current', 'step')
    expect(within(pasos[1]!).getByText('Revisar y dar visto bueno')).toBeInTheDocument()
  })

  it('la hoja de ruta lista cada movimiento con quién, cuándo, de dónde a dónde y el comentario', async () => {
    mostrar(() => expedienteDerivado())

    const hoja = await screen.findByRole('list', { name: 'Hoja de ruta' })
    const movimientos = within(hoja).getAllByRole('listitem')
    expect(movimientos).toHaveLength(2)
    expect(movimientos[0]).toHaveTextContent('Presentado')
    expect(movimientos[0]).toHaveTextContent('Rosa Mendoza, Administrado')
    expect(movimientos[0]).toHaveTextContent('01/12/2026 a las 10:00 a. m.')
    expect(movimientos[1]).toHaveTextContent('Derivado')
    expect(movimientos[1]).toHaveTextContent('De Mesa de partes a Secretaría')
    expect(movimientos[1]).toHaveTextContent('Carmen Soto, Mesa de partes')
    expect(movimientos[1]).toHaveTextContent('Atender con prioridad.')
    expect(within(movimientos[1]!).queryByText('Desvío')).not.toBeInTheDocument()
  })

  it('un movimiento que desvió la ruta lo marca con texto y muestra el motivo', async () => {
    const desvio = expedienteDerivado()
    mostrar(() => ({
      ...desvio,
      movimientos: [
        ...desvio.movimientos.slice(0, 1),
        { ...desvio.movimientos[1], hacia: 'Tesorería', comentario: 'El trámite lleva un cobro pendiente.', esDesvio: true },
      ],
    }))

    const hoja = await screen.findByRole('list', { name: 'Hoja de ruta' })
    const derivado = within(hoja).getAllByRole('listitem')[1]!
    expect(within(derivado).getByText('Desvío de la ruta sugerida')).toBeInTheDocument()
    expect(derivado).toHaveTextContent('El trámite lleva un cobro pendiente.')
  })

  it('los documentos se descargan por su enlace con el nombre y el tamaño', async () => {
    mostrar(() => expedienteDeGestion({ adjuntos: [ADJUNTO_CARTA] }))

    const enlace = await screen.findByRole('link', { name: 'carta-poder.pdf' })
    expect(enlace.getAttribute('href')).toMatch(/\/gestion\/expedientes\/e1\/documentos\/ad2\/contenido$/)
    expect(screen.getByText('0.5 MB')).toBeInTheDocument()
  })

  // Acciones según el rol y el estado

  it('en revisión, mesa de partes ve «Verificar los requisitos» y no tiene botones sueltos de derivar ni de observar', async () => {
    mostrar(() => expedienteDeGestion())

    expect(await screen.findByRole('link', { name: 'Verificar los requisitos' })).toHaveAttribute('href', '/institucion/expedientes/e1/verificar')
    expect(screen.queryByRole('button', { name: /Derivar|Observar/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: /Derivar|Observar/ })).not.toBeInTheDocument()
  })

  it('derivado, la responsable ve «Tomar el expediente» y «Devolver al área anterior»', async () => {
    mostrar(() => expedienteDerivado())

    expect(await screen.findByRole('button', { name: 'Tomar el expediente' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Devolver al área anterior' })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Verificar los requisitos' })).not.toBeInTheDocument()
  })

  it('tomar envía la versión que vio la persona y deja el expediente en atención', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(() => expedienteDerivado(), { [TOMAR]: () => Response.json(EN_ATENCION()) })

    await usuario.click(await screen.findByRole('button', { name: 'Tomar el expediente' }))

    expect(await screen.findByText('En atención')).toBeInTheDocument()
    expect(await api.cuerpoDe(TOMAR)).toEqual({ versionEsperada: 2 })
    expect(screen.queryByRole('button', { name: 'Tomar el expediente' })).not.toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('Tomó el expediente 2026-000007.')
  })

  it('devolver pide el motivo, lo envía con la versión y avisa del resultado', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(() => expedienteDerivado(), {
      [DEVOLVER]: () => Response.json(expedienteDeGestion({ version: 3, accionesPermitidas: [] })),
    })

    await usuario.click(await screen.findByRole('button', { name: 'Devolver al área anterior' }))
    const dialogo = screen.getByRole('dialog', { name: 'Devolver al área anterior' })
    await usuario.type(within(dialogo).getByLabelText('Motivo'), 'No es de esta área.')
    await usuario.click(within(dialogo).getByRole('button', { name: 'Devolver' }))

    expect(await screen.findByText('Devolvió el expediente 2026-000007 al área anterior.')).toBeInTheDocument()
    expect(await api.cuerpoDe(DEVOLVER)).toEqual({ versionEsperada: 2, motivo: 'No es de esta área.', tipo: 'correccion' })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('devolver sin motivo no envía nada y deja el foco en el campo con el mensaje (RNF-16)', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(() => expedienteDerivado())
    await usuario.click(await screen.findByRole('button', { name: 'Devolver al área anterior' }))

    await usuario.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Devolver' }))

    const campo = within(screen.getByRole('dialog')).getByLabelText('Motivo')
    expect(campo).toHaveFocus()
    expect(campo).toHaveAccessibleDescription('Escriba el motivo con al menos 3 letras.')
    expect(api.veces(DEVOLVER)).toBe(0)
  })

  it('el motivo de la devolución admite como máximo 500 caracteres', async () => {
    const usuario = userEvent.setup()
    mostrar(() => expedienteDerivado())

    await usuario.click(await screen.findByRole('button', { name: 'Devolver al área anterior' }))

    expect(within(screen.getByRole('dialog')).getByLabelText('Motivo')).toHaveAttribute('maxlength', '500')
  })

  it('en atención pide adjuntar la respuesta en PDF y no deja enviar a aprobación sin ella', async () => {
    mostrar(() => EN_ATENCION())

    expect(await screen.findByLabelText('Adjuntar el documento resultado (PDF)')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Enviar a aprobación' })).toBeDisabled()
    expect(screen.getByText('Adjunte primero el documento resultado en PDF.')).toBeInTheDocument()
  })

  // T518 (FR-329): Dirección ve dos zonas para adjuntar y cada una dice para qué es.
  const INTERNO_DE_PRUEBA = {
    id: 'ad7',
    rol: 'interno',
    nombre: 'informe-de-direccion.pdf',
    tipoContenido: 'pdf',
    tamanoBytes: 131_072,
    sha256: 'd'.repeat(64),
    subidoEn: '2026-12-03T15:00:00Z',
    area: 'Dirección',
    subidoPor: 'Ana Quispe',
  }

  it('T518: en el paso de aprobar y firmar distingue la zona del documento resultado de la de los documentos internos', async () => {
    mostrar(() =>
      EN_ATENCION({
        adjuntos: [INTERNO_DE_PRUEBA],
        legajo: { documentosDelAdministrado: [], documentosInternos: [INTERNO_DE_PRUEBA] },
      }),
    )

    const resultado = within(await screen.findByRole('group', { name: 'Adjuntar el documento resultado' }))
    expect(resultado.getByText('Es el único documento que recibe el administrado. Lo emite Dirección y se firma.')).toBeInTheDocument()
    expect(resultado.getByText('Seleccionar archivo')).toBeVisible()
    const interno = within(screen.getByRole('group', { name: 'Adjuntar documento interno' }))
    expect(interno.getByText('Nunca se entrega al administrado y no es el documento resultado.')).toBeInTheDocument()
    expect(interno.getByRole('button', { name: 'Seleccionar archivo' })).toBeVisible()
  })

  it('T518: un documento interno subido por Dirección no cuenta como documento resultado ni deja enviar a aprobación', async () => {
    mostrar(() =>
      EN_ATENCION({
        adjuntos: [INTERNO_DE_PRUEBA],
        legajo: { documentosDelAdministrado: [], documentosInternos: [INTERNO_DE_PRUEBA] },
      }),
    )

    const legajo = within(await screen.findByRole('region', { name: 'Legajo' }))
    expect(legajo.getByRole('group', { name: 'Documentos internos' })).toBeInTheDocument()
    expect(legajo.queryByRole('group', { name: 'Documento resultado' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Enviar a aprobación' })).toBeDisabled()
    expect(screen.getByText('Adjunte primero el documento resultado en PDF.')).toBeInTheDocument()
  })

  it('adjuntar la respuesta la sube con la versión vigente y deja enviar a aprobación con la huella a la vista', async () => {
    const usuario = userEvent.setup()
    let adjuntos: object[] = []
    const subir = vi.fn<SubirRespuesta>(async () => {
      adjuntos = [ADJUNTO_RESPUESTA]
      return ADJUNTO_RESPUESTA
    })
    mostrar(() => EN_ATENCION({ adjuntos }), {}, subir)

    await usuario.upload(await screen.findByLabelText('Adjuntar el documento resultado (PDF)'), pdf())

    expect(await screen.findByText('respuesta.pdf')).toBeInTheDocument()
    expect(subir).toHaveBeenCalledWith('e1', expect.any(File), 3)
    expect(screen.getByText(`Huella SHA-256 ${'c'.repeat(64)}`)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Enviar a aprobación' })).toBeEnabled()
  })

  it('solo acepta un PDF y no sube otro tipo de archivo', async () => {
    const usuario = userEvent.setup({ applyAccept: false })
    const subir = vi.fn<SubirRespuesta>()
    mostrar(() => EN_ATENCION(), {}, subir)

    await usuario.upload(await screen.findByLabelText('Adjuntar el documento resultado (PDF)'), new File(['x'], 'foto.png', { type: 'image/png' }))

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('Solo se permite un archivo PDF.')
    expect(alerta).toHaveFocus()
    expect(subir).not.toHaveBeenCalled()
  })

  it('si el servidor rechaza la respuesta muestra su mensaje con el foco', async () => {
    const usuario = userEvent.setup()
    const subir = vi.fn<SubirRespuesta>(async () => {
      throw new ErrorDeApi(415, 'archivo_no_permitido')
    })
    mostrar(() => EN_ATENCION(), {}, subir)

    await usuario.upload(await screen.findByLabelText('Adjuntar el documento resultado (PDF)'), pdf())

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('El archivo no tiene un formato permitido.')
    expect(alerta).toHaveFocus()
  })

  it('enviar a aprobación manda la versión y deja el expediente para la firma de dirección', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(() => EN_ATENCION({ adjuntos: [ADJUNTO_RESPUESTA] }), {
      [ENVIAR]: () => Response.json(expedienteDerivado({ estado: 'para_aprobacion', version: 4, accionesPermitidas: [], adjuntos: [ADJUNTO_RESPUESTA] })),
    })

    await usuario.click(await screen.findByRole('button', { name: 'Enviar a aprobación' }))

    expect(await screen.findByText('Para aprobación y firma')).toBeInTheDocument()
    expect(await api.cuerpoDe(ENVIAR)).toEqual({ versionEsperada: 3 })
    expect(screen.getByRole('status')).toHaveTextContent('Envió el expediente 2026-000007 a aprobación.')
  })

  it('el director ve «Devolver al área anterior» en un expediente para aprobación y ningún botón de firma todavía', async () => {
    mostrar(() => expedienteDerivado({ estado: 'para_aprobacion', version: 4, accionesPermitidas: ['resolver', 'devolver'] }))

    expect(await screen.findByRole('button', { name: 'Devolver al área anterior' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Aprobar|Denegar|Firmar/ })).not.toBeInTheDocument()
  })

  it('T448: con resolver, el director ve «Revisar y firmar», que abre la pantalla 58 en la misma pestaña (FR-289)', async () => {
    mostrar(() => expedienteDerivado({ estado: 'para_aprobacion', version: 4, accionesPermitidas: ['resolver', 'devolver'] }))

    const enlace = await screen.findByRole('link', { name: 'Revisar y firmar' })
    expect(enlace).toHaveAttribute('href', '/institucion/expedientes/e1/resolver')
    expect(enlace).not.toHaveAttribute('target')
    expect(screen.queryByText('No tiene acciones disponibles para este expediente.')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Aprobar|Denegar|Firmar/ })).not.toBeInTheDocument()
  })

  it('T448: quien no tiene resolver no ve «Revisar y firmar» aunque el expediente esté para aprobación', async () => {
    mostrar(() => expedienteDerivado({ estado: 'para_aprobacion', version: 4, accionesPermitidas: [] }))

    expect(await screen.findByText('No tiene acciones disponibles para este expediente.')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Revisar y firmar' })).not.toBeInTheDocument()
  })

  // T446 (bloque B de la enmienda 23; FR-248, FR-302, FR-303): acciones del resuelto y del notificado

  it('resuelto, quien puede notificar ve «Notificar al administrado», que abre la pantalla 59 en la misma pestaña', async () => {
    mostrar(() => expedienteParaNotificar())

    const enlace = await screen.findByRole('link', { name: 'Notificar al administrado' })
    expect(enlace).toHaveAttribute('href', '/institucion/expedientes/e1/notificar')
    expect(enlace).not.toHaveAttribute('target')
    expect(screen.queryByRole('button', { name: 'Devolver para corregir la respuesta' })).not.toBeInTheDocument()
  })

  // T490 (enmienda 32, FR-318): firmada la respuesta ya no se devuelve; el botón queda deshabilitado y dice por qué.
  it('resuelto, «Devolver al área anterior» está deshabilitado y explica que la respuesta ya está firmada', async () => {
    mostrar(() => expedienteResuelto({ accionesPermitidas: [] }))

    const boton = await screen.findByRole('button', { name: 'Devolver al área anterior' })
    expect(boton).toBeDisabled()
    expect(boton).toHaveAccessibleDescription('La respuesta ya está firmada y no puede devolverse.')
    expect(screen.queryByRole('button', { name: 'Devolver para corregir la respuesta' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Notificar al administrado' })).not.toBeInTheDocument()
  })

  it('notificado, ve «Ver la notificación» y «Archivar el expediente»', async () => {
    mostrar(() => expedienteNotificado())

    expect(await screen.findByRole('link', { name: 'Ver la notificación' })).toHaveAttribute('href', '/institucion/expedientes/e1/notificar')
    expect(screen.getByRole('button', { name: 'Archivar el expediente' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Archivar como no presentado' })).not.toBeInTheDocument()
    expect(screen.queryByText('No tiene acciones disponibles para este expediente.')).not.toBeInTheDocument()
  })

  it('archivar el notificado pide el motivo, lo envía con la versión y avisa del resultado (FR-303)', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(() => expedienteNotificado(), {
      [ARCHIVAR]: () => Response.json(expedienteNotificado({ estado: 'archivado', version: 8, accionesPermitidas: [] })),
    })

    await usuario.click(await screen.findByRole('button', { name: 'Archivar el expediente' }))
    const dialogo = screen.getByRole('dialog', { name: 'Archivar el expediente' })
    expect(within(dialogo).getByLabelText('Motivo')).toHaveAttribute('maxlength', '500')
    await usuario.type(within(dialogo).getByLabelText('Motivo'), 'Trámite concluido.')
    await usuario.click(within(dialogo).getByRole('button', { name: 'Archivar' }))

    expect(await screen.findByText('Archivó el expediente 2026-000007.')).toBeInTheDocument()
    expect(await api.cuerpoDe(ARCHIVAR)).toEqual({ versionEsperada: 7, motivo: 'Trámite concluido.' })
    expect(screen.queryByRole('button', { name: 'Archivar el expediente' })).not.toBeInTheDocument()
  })

  it('archivar el notificado sin motivo no envía nada', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(() => expedienteNotificado())
    await usuario.click(await screen.findByRole('button', { name: 'Archivar el expediente' }))

    await usuario.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Archivar' }))

    expect(within(screen.getByRole('dialog')).getByLabelText('Motivo')).toHaveFocus()
    expect(api.veces(ARCHIVAR)).toBe(0)
  })

  it('notificado, quien no puede archivar solo ve «Ver la notificación»', async () => {
    mostrar(() => expedienteNotificado({ accionesPermitidas: [] }))

    expect(await screen.findByRole('link', { name: 'Ver la notificación' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Archivar el expediente' })).not.toBeInTheDocument()
  })

  it('una persona sin acciones sobre el expediente lo dice y no ofrece botones', async () => {
    mostrar(() => expedienteDerivado({ accionesPermitidas: [] }))

    expect(await screen.findByText('No tiene acciones disponibles para este expediente.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Tomar|Devolver|Enviar/ })).not.toBeInTheDocument()
  })

  // Observación vigente (enmienda 17)

  it('con la subsanación vigente muestra la observación y hasta cuándo puede subsanar, sin ofrecer archivar', async () => {
    mostrar(() => expedienteObservado(false))

    const observacion = await screen.findByRole('region', { name: 'Observación vigente' })
    expect(within(observacion).getByText('La solicitud no tiene firma.')).toBeInTheDocument()
    expect(within(observacion).getByText('Solicitud firmada')).toBeInTheDocument()
    expect(within(observacion).getByText('Subsanar hasta el 03/12/2026 a las 11:20 a. m.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Archivar como no presentado' })).not.toBeInTheDocument()
  })

  it('la observación vigente dice cuándo surte efecto su notificación (T409, FR-294)', async () => {
    mostrar(() =>
      expedienteObservado(false, {
        observacion: {
          motivo: 'La solicitud no tiene firma.',
          requisitos: ['Solicitud firmada'],
          subsanarHasta: '2026-12-03T16:20:00Z',
          vencida: false,
          surteEfectoEn: '2026-12-01T13:00:00Z',
        },
      }),
    )

    const observacion = await screen.findByRole('region', { name: 'Observación vigente' })
    expect(within(observacion).getByText('La notificación surte efecto el 01/12/2026 a las 8:00 a. m.')).toBeInTheDocument()
  })

  it('sin notificación la observación vigente no menciona cuándo surte efecto', async () => {
    mostrar(() => expedienteObservado(false))

    const observacion = await screen.findByRole('region', { name: 'Observación vigente' })
    expect(within(observacion).queryByText(/surte efecto/)).not.toBeInTheDocument()
  })

  it('con la subsanación vencida lo dice y ofrece «Archivar como no presentado»', async () => {
    mostrar(() => expedienteObservado(true))

    const observacion = await screen.findByRole('region', { name: 'Observación vigente' })
    expect(within(observacion).getByText('La subsanación venció el 03/12/2026 a las 11:20 a. m.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Archivar como no presentado' })).toBeInTheDocument()
  })

  it('archivar como no presentado envía el motivo con la versión y deja el expediente archivado', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(() => expedienteObservado(true), {
      [ARCHIVAR]: () => Response.json(expedienteObservado(true, { estado: 'archivado', version: 3, observacion: undefined, accionesPermitidas: [] })),
    })

    await usuario.click(await screen.findByRole('button', { name: 'Archivar como no presentado' }))
    const dialogo = screen.getByRole('dialog', { name: 'Archivar como no presentado' })
    await usuario.type(within(dialogo).getByLabelText('Motivo'), 'No subsanó dentro del plazo.')
    await usuario.click(within(dialogo).getByRole('button', { name: 'Archivar' }))

    expect(await screen.findByText('Archivó el expediente 2026-000007 como no presentado.')).toBeInTheDocument()
    expect(await api.cuerpoDe(ARCHIVAR)).toEqual({ versionEsperada: 2, motivo: 'No subsanó dentro del plazo.' })
    await waitFor(() => expect(screen.queryByRole('region', { name: 'Observación vigente' })).not.toBeInTheDocument())
  })

  it('un expediente que no está observado no muestra la sección de observación', async () => {
    mostrar(() => expedienteDeGestion())

    await screen.findByRole('heading', { level: 1, name: 'Expediente 2026-000007' })
    expect(screen.queryByRole('region', { name: 'Observación vigente' })).not.toBeInTheDocument()
  })

  // Conflicto, expediente propio y errores

  it('si otra persona cambió el expediente muestra el mensaje y «Actualizar» vuelve a cargarlo', async () => {
    const usuario = userEvent.setup()
    let version = expedienteDerivado()
    const api = mostrar(() => version, { [TOMAR]: () => problema(409, 'conflicto_de_estado') })

    await usuario.click(await screen.findByRole('button', { name: 'Tomar el expediente' }))
    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('Otra persona cambió este expediente mientras usted lo revisaba.')
    expect(alerta).toHaveFocus()
    version = EN_ATENCION({ version: 3 })
    await usuario.click(screen.getByRole('button', { name: 'Actualizar' }))

    expect(await screen.findByText('En atención')).toBeInTheDocument()
    expect(api.veces(OBTENER)).toBe(2)
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('una transición que el estado no admite se explica y ofrece actualizar', async () => {
    const usuario = userEvent.setup()
    mostrar(() => expedienteDerivado(), { [TOMAR]: () => problema(409, 'transicion_no_permitida') })

    await usuario.click(await screen.findByRole('button', { name: 'Tomar el expediente' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Esa acción no está permitida para el estado actual del expediente.')
    expect(screen.getByRole('button', { name: 'Actualizar' })).toBeInTheDocument()
  })

  it('enviar a aprobación sin la respuesta guardada muestra el mensaje del servidor', async () => {
    const usuario = userEvent.setup()
    mostrar(() => EN_ATENCION({ adjuntos: [ADJUNTO_RESPUESTA] }), { [ENVIAR]: () => problema(422, 'documento_de_respuesta_requerido') })

    await usuario.click(await screen.findByRole('button', { name: 'Enviar a aprobación' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Falta el documento de respuesta.')
  })

  it('el expediente propio queda bloqueado y no muestra ningún dato ni acción', async () => {
    mostrar(() => ({}), { [OBTENER]: () => problema(403, 'expediente_propio') })

    expect(await screen.findByRole('heading', { level: 1, name: 'No puede gestionar este expediente' })).toBeInTheDocument()
    expect(screen.getByText('No puede gestionar un expediente propio ni uno presentado para usted.', { exact: false })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Volver a la bandeja' })).toHaveAttribute('href', '/institucion/bandeja')
    expect(screen.queryByRole('list', { name: 'Hoja de ruta' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button')).not.toBeInTheDocument()
  })

  it('un expediente inexistente o de otra institución se informa sin detalles', async () => {
    mostrar(() => ({}), { [OBTENER]: () => problema(404, 'no_encontrado') })

    expect(await screen.findByRole('heading', { name: 'No encontramos este expediente' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Volver a la bandeja' })).toHaveAttribute('href', '/institucion/bandeja')
  })

  it('si falla la carga ofrece reintentar', async () => {
    mostrar(() => ({}), { [OBTENER]: () => problema(500, 'desconocido') })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Reintentar|Intentar de nuevo/ })).toBeInTheDocument()
  })
})
