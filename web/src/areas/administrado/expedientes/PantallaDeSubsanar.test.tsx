import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { ErrorDeApi } from '../../../api/errores'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeSubsanar, type SubirSubsanacion } from './PantallaDeSubsanar'

const OBTENER = 'GET /expedientes/e1'
const SUBSANAR = 'POST /expedientes/e1/subsanar'

const EXPEDIENTE = {
  id: 'e1',
  numero: '2026-000118',
  tramite: 'Constancia de estudios',
  estado: 'observado',
  paraBeneficiario: 'Luis Quispe Ramos',
  nota: 'Su trámite tiene una observación. Corríjala para continuar.',
  actualizadoEn: '2026-12-01T16:20:00Z',
  presentadoEn: '2026-12-01T15:00:00Z',
  plazoSuspendido: true,
  costo: '0.00',
  observacion: {
    motivo: 'La carta poder no tiene firma.',
    requisitos: ['Carta poder simple'],
    requisitosObservados: [{ clave: 'r2', texto: 'Carta poder simple', nombreDocumento: 'Carta poder simple' }],
    subsanarHasta: '2026-12-03T16:20:00Z',
    vencida: false,
  },
}

const ADJUNTO = {
  id: 'a1',
  rol: 'subsanacion' as const,
  nombre: 'carta-poder.pdf',
  tipoContenido: 'pdf' as const,
  tamanoBytes: 1_048_576,
  sha256: 'a'.repeat(64),
  subidoEn: '2026-12-02T15:00:00Z',
}

function pdf(nombre = 'carta-poder.pdf', tamano = 1024) {
  return new File([new Uint8Array(tamano)], nombre, { type: 'application/pdf' })
}

function mostrar(expediente: () => object = () => EXPEDIENTE, subir: SubirSubsanacion = vi.fn(async () => ADJUNTO), respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [OBTENER]: () => Response.json(expediente()),
    [SUBSANAR]: () => Response.json({ ...EXPEDIENTE, estado: 'en_revision', plazoSuspendido: false, observacion: undefined }),
    ...respuestas,
  })
  renderizar(<PantallaDeSubsanar cliente={api.cliente} expedienteId="e1" subir={subir} />, { ruta: '/expedientes/e1/subsanar' })
  return api
}

async function adjuntar(usuario: ReturnType<typeof userEvent.setup>, archivo = pdf()) {
  await usuario.upload(await screen.findByLabelText('Adjuntar documento corregido'), archivo)
  await screen.findByText(archivo.name)
}

/** Pantalla 46 (T293, FR-215, FR-231, FR-263, RNF-16): subsanar la observación. */
describe('PantallaDeSubsanar (pantalla 46)', () => {
  it('mientras carga avisa con un estado ocupado', () => {
    mostrar(undefined, undefined, { [OBTENER]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true')
  })

  it('muestra qué se observó, qué requisito y hasta cuándo puede corregirlo', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { level: 1, name: 'Subsanar la observación' })).toBeInTheDocument()
    expect(screen.getByText('Expediente 2026-000118')).toBeInTheDocument()
    expect(screen.getByText('Para Luis Quispe Ramos')).toBeInTheDocument()
    expect(screen.getByText('La carta poder no tiene firma.')).toBeInTheDocument()
    const requisitos = within(screen.getByRole('list', { name: 'Requisitos observados' }))
    expect(requisitos.getAllByRole('listitem').map((requisito) => requisito.textContent)).toEqual(['Carta poder simple'])
    expect(screen.getByText('Tiene hasta el 03/12/2026 a las 11:20 a. m. para subsanar.')).toBeInTheDocument()
  })

  it('sin archivo no deja enviar y lo explica', async () => {
    mostrar()

    expect(await screen.findByRole('button', { name: 'Enviar subsanación' })).toBeDisabled()
    expect(screen.getByText('Adjunte el documento corregido de cada requisito observado.')).toBeInTheDocument() // enmienda 19
  })

  it('muestra el progreso de la subida y luego el archivo, con el envío habilitado', async () => {
    const usuario = userEvent.setup()
    let terminar: () => void = () => undefined
    const subir = vi.fn<SubirSubsanacion>(async (_expediente, _archivo, alProgreso) => {
      alProgreso(40)
      await new Promise<void>((resolver) => (terminar = resolver))
      return ADJUNTO
    })
    mostrar(undefined, subir)

    await usuario.upload(await screen.findByLabelText('Adjuntar documento corregido'), pdf())

    expect(await screen.findByRole('progressbar', { name: 'Subiendo carta-poder.pdf' })).toHaveAttribute('aria-valuenow', '40')
    expect(subir).toHaveBeenCalledWith('e1', expect.any(File), expect.any(Function), 'r2')
    terminar()
    expect(await screen.findByText('carta-poder.pdf')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Enviar subsanación' })).toBeEnabled()
  })

  it('pide un documento corregido por cada requisito observado, lo sube con su requisito y no deja enviar sin todos (T400)', async () => {
    const usuario = userEvent.setup()
    let siguiente = 0
    const subir = vi.fn<SubirSubsanacion>(async (_expediente, archivo) => ({ ...ADJUNTO, id: `a${++siguiente}`, nombre: archivo.name }))
    const api = mostrar(
      () => ({
        ...EXPEDIENTE,
        observacion: {
          ...EXPEDIENTE.observacion,
          requisitos: ['Solicitud firmada', 'Carta poder simple'],
          requisitosObservados: [
            { clave: 'r1', texto: 'Solicitud firmada', nombreDocumento: 'Solicitud' },
            { clave: 'r2', texto: 'Carta poder simple', nombreDocumento: 'Carta poder simple' },
          ],
        },
      }),
      subir,
    )

    const solicitud = within(await screen.findByRole('group', { name: 'Solicitud' }))
    const carta = within(screen.getByRole('group', { name: 'Carta poder simple' }))
    await usuario.upload(solicitud.getByLabelText('Adjuntar documento corregido'), pdf('solicitud-firmada.pdf'))
    await solicitud.findByText('solicitud-firmada.pdf')

    expect(subir).toHaveBeenLastCalledWith('e1', expect.any(File), expect.any(Function), 'r1')
    expect(screen.getByRole('button', { name: 'Enviar subsanación' })).toBeDisabled()
    expect(screen.getByText('Adjunte el documento corregido de cada requisito observado.')).toBeInTheDocument()

    await usuario.upload(carta.getByLabelText('Adjuntar documento corregido'), pdf('carta-firmada.pdf'))
    await carta.findByText('carta-firmada.pdf')
    expect(subir).toHaveBeenLastCalledWith('e1', expect.any(File), expect.any(Function), 'r2')
    await usuario.click(screen.getByRole('button', { name: 'Enviar subsanación' }))

    await screen.findByRole('heading', { name: 'Recibimos su subsanación' })
    expect(await api.cuerpoDe(SUBSANAR)).toEqual({ adjuntoIds: ['a1', 'a2'] })
  })

  it('si lo observado no pide documentos sube el documento sin requisito (T400)', async () => {
    const usuario = userEvent.setup()
    const subir = vi.fn<SubirSubsanacion>(async () => ADJUNTO)
    mostrar(
      () => ({
        ...EXPEDIENTE,
        observacion: {
          ...EXPEDIENTE.observacion,
          requisitos: ['Relación con el estudiante'],
          requisitosObservados: [{ clave: 'relacion_estudiante', texto: 'Relación con el estudiante' }],
        },
      }),
      subir,
    )

    await adjuntar(usuario)

    expect(subir).toHaveBeenCalledWith('e1', expect.any(File), expect.any(Function), undefined)
    expect(screen.queryByRole('group')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Enviar subsanación' })).toBeEnabled()
  })

  it('T503: la zona de adjuntar muestra un botón visible «Seleccionar archivo»', async () => {
    mostrar()

    const boton = await screen.findByText('Seleccionar archivo')
    expect(boton.className).not.toContain('sr-only')
    expect(screen.getByLabelText('Adjuntar documento corregido')).toHaveAttribute('type', 'file')
  })

  it('T503: si la subida falla la barra no muestra 100 % y el error dice la causa', async () => {
    const usuario = userEvent.setup()
    const subir = vi.fn<SubirSubsanacion>(async (_expediente, _archivo, alProgreso) => {
      alProgreso(100)
      throw new ErrorDeApi(415, 'archivo_no_permitido')
    })
    mostrar(undefined, subir)

    await usuario.upload(await screen.findByLabelText('Adjuntar documento corregido'), pdf())

    expect(await screen.findByRole('alert')).toHaveTextContent('El archivo no tiene un formato permitido.')
    expect(screen.getByText('No se pudo subir carta-poder.pdf')).toBeInTheDocument()
    expect(screen.getByRole('progressbar', { name: 'Subiendo carta-poder.pdf' })).not.toHaveAttribute('aria-valuenow', '100')
  })

  it('T503: con éxito la barra llega a 100 %', async () => {
    const usuario = userEvent.setup()
    mostrar()

    await adjuntar(usuario)

    expect(screen.getByRole('progressbar', { name: 'Subiendo carta-poder.pdf' })).toHaveAttribute('aria-valuenow', '100')
  })

  it('un formato no permitido muestra el mensaje con el foco', async () => {
    const usuario = userEvent.setup()
    const subir = vi.fn<SubirSubsanacion>(async () => {
      throw new ErrorDeApi(415, 'archivo_no_permitido')
    })
    mostrar(undefined, subir)

    await usuario.upload(await screen.findByLabelText('Adjuntar documento corregido'), pdf('foto.pdf'))

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('El archivo no tiene un formato permitido.')
    expect(alerta).toHaveFocus()
    expect(screen.getByRole('button', { name: 'Enviar subsanación' })).toBeDisabled()
  })

  it('un archivo de más de 5 MB se rechaza sin subirlo', async () => {
    const usuario = userEvent.setup()
    const subir = vi.fn<SubirSubsanacion>()
    mostrar(undefined, subir)

    await usuario.upload(await screen.findByLabelText('Adjuntar documento corregido'), pdf('grande.pdf', 5 * 1024 * 1024 + 1))

    expect(await screen.findByRole('alert')).toHaveTextContent('supera los 5 MB')
    expect(subir).not.toHaveBeenCalled()
  })

  it('quitar un documento lo saca de la lista y deja de enviarlo', async () => {
    const usuario = userEvent.setup()
    mostrar()
    await adjuntar(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Quitar carta-poder.pdf' }))

    expect(screen.queryByText('carta-poder.pdf')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Enviar subsanación' })).toBeDisabled()
  })

  it('el comentario es opcional y admite como máximo 500 caracteres', async () => {
    mostrar()

    expect(await screen.findByLabelText('Comentario (opcional)')).toHaveAttribute('maxlength', '500')
  })

  it('envía los documentos subidos y el comentario, y confirma que el trámite volvió a revisión', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await adjuntar(usuario)

    await usuario.type(screen.getByLabelText('Comentario (opcional)'), 'Adjunto la carta poder firmada.')
    await usuario.click(screen.getByRole('button', { name: 'Enviar subsanación' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Recibimos su subsanación' })).toBeInTheDocument()
    expect(screen.getByText('Su expediente volvió a revisión y el plazo de atención se reanudó.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ver el seguimiento' })).toHaveAttribute('href', '/expedientes/e1')
    expect(await api.cuerpoDe(SUBSANAR)).toEqual({ adjuntoIds: ['a1'], comentario: 'Adjunto la carta poder firmada.' })
  })

  it('sin comentario no lo envía', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await adjuntar(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Enviar subsanación' }))

    await screen.findByRole('heading', { name: 'Recibimos su subsanación' })
    expect(await api.cuerpoDe(SUBSANAR)).toEqual({ adjuntoIds: ['a1'] })
  })

  it('mientras envía deshabilita el botón para que un doble clic no envíe dos veces', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(undefined, undefined, { [SUBSANAR]: () => new Promise<Response>(() => undefined) })
    await adjuntar(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Enviar subsanación' }))

    expect(await screen.findByRole('button', { name: 'Enviando…' })).toBeDisabled()
    expect(api.veces(SUBSANAR)).toBe(1)
  })

  it('si el servidor rechaza el envío muestra el mensaje con el foco y conserva lo adjuntado', async () => {
    const usuario = userEvent.setup()
    mostrar(undefined, undefined, { [SUBSANAR]: () => problema(409, 'transicion_no_permitida') })
    await adjuntar(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Enviar subsanación' }))

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('Esa acción no está permitida para el estado actual del expediente.')
    expect(alerta).toHaveFocus()
    expect(screen.getByText('carta-poder.pdf')).toBeInTheDocument()
  })

  it('con el plazo vencido lo dice y no ofrece subsanar', async () => {
    mostrar(() => ({ ...EXPEDIENTE, observacion: { ...EXPEDIENTE.observacion, vencida: true } }))

    expect(await screen.findByRole('heading', { level: 1, name: 'El plazo para subsanar venció' })).toBeInTheDocument()
    expect(screen.getByText('El plazo terminó el 03/12/2026 a las 11:20 a. m. La institución puede archivar el trámite como no presentado.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ir a mi casilla' })).toHaveAttribute('href', '/casilla')
    expect(screen.queryByLabelText('Adjuntar documento corregido')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Enviar subsanación' })).not.toBeInTheDocument()
  })

  it('un expediente sin observación pendiente lo dice y lleva al seguimiento', async () => {
    mostrar(() => ({ ...EXPEDIENTE, estado: 'en_revision', observacion: undefined }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Este expediente no tiene observaciones pendientes' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ver el seguimiento' })).toHaveAttribute('href', '/expedientes/e1')
    expect(screen.queryByRole('button', { name: 'Enviar subsanación' })).not.toBeInTheDocument()
  })

  it('un expediente ajeno o inexistente se informa sin detalles', async () => {
    mostrar(undefined, undefined, { [OBTENER]: () => problema(404, 'no_encontrado') })

    expect(await screen.findByRole('heading', { name: 'No encontramos este expediente' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ir a mi casilla' })).toHaveAttribute('href', '/casilla')
  })

  it('si falla la carga ofrece reintentar', async () => {
    mostrar(undefined, undefined, { [OBTENER]: () => problema(500, 'desconocido') })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByRole('button', { name: /Reintentar|Intentar de nuevo/ })).toBeInTheDocument())
  })
})
