import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { ADJUNTO_RESPUESTA, ADJUNTO_SOLICITUD, expedienteParaAprobacion, expedienteResuelto, FIRMA } from '../datosDePrueba'
import { enlaceDelDocumento } from './comunes'
import { PantallaDeResolver } from './PantallaDeResolver'

const OBTENER = 'GET /gestion/expedientes/e1'
const RESOLVER = 'POST /gestion/expedientes/e1/resolver'
const DEVOLVER = 'POST /gestion/expedientes/e1/devolver'

const HUELLA = ADJUNTO_RESPUESTA.sha256
const OTRA_HUELLA = 'd'.repeat(64)

function mostrar(expediente: () => object = () => expedienteParaAprobacion(), respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [OBTENER]: () => Response.json(expediente()),
    [RESOLVER]: () => Response.json(expedienteResuelto()),
    [DEVOLVER]: () => Response.json(expedienteParaAprobacion({ estado: 'en_atencion', version: 6, accionesPermitidas: [] })),
    ...respuestas,
  })
  renderizar(<PantallaDeResolver cliente={api.cliente} expedienteId="e1" />, { ruta: '/institucion/expedientes/e1/resolver' })
  return api
}

/** Pares de etiqueta y valor de una lista de datos dentro de la región indicada. */
function datosDe(region: HTMLElement): [string, string][] {
  return [...region.querySelectorAll('dt')].map((etiqueta) => [etiqueta.textContent ?? '', etiqueta.nextElementSibling?.textContent ?? ''])
}

async function elegirDenegar(usuario: ReturnType<typeof userEvent.setup>) {
  await usuario.click(within(await screen.findByRole('group', { name: '¿Qué resuelve?' })).getByRole('radio', { name: 'Denegar' }))
}

/**
 * Pantalla 58 (T299, bloque A de la enmienda 23; FR-246, FR-247, FR-302, FR-305, RNF-16, RNF-31): aprobar o denegar y firmar con
 * firma electrónica simple, con los estados del prototipo `AprobarFirmar` (normal, denegando, sin motivo, sin documento, firmando,
 * éxito y posible alteración).
 */
describe('PantallaDeResolver (pantalla 58)', () => {
  it('mientras carga avisa con un estado ocupado', () => {
    mostrar(undefined, { [OBTENER]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true')
  })

  describe('normal', () => {
    it('muestra el expediente, quién lo presentó y el estudiante sin dos puntos, y el camino de vuelta a la bandeja', async () => {
      mostrar()

      expect(await screen.findByRole('heading', { level: 1, name: 'Aprobar o denegar y firmar' })).toBeInTheDocument()
      expect(screen.getByText('2026-000007')).toHaveClass('whitespace-nowrap')
      expect(screen.getByText(/Constancia de estudios · Solicitante Rosa Mendoza · Estudiante Luis Quispe Ramos/)).toBeInTheDocument()
      expect(screen.getByRole('link', { name: 'Volver a mi bandeja' })).toHaveAttribute('href', '/institucion/bandeja')
      expect(document.body).not.toHaveTextContent(/[Ss]olicitante:|[Ee]studiante:/)
    })

    it('muestra el documento de respuesta vigente con su enlace y su huella SHA-256, y no los demás documentos', async () => {
      mostrar()

      const documento = await screen.findByRole('region', { name: 'Documento resultado' })
      expect(within(documento).getByText(ADJUNTO_RESPUESTA.nombre)).toBeInTheDocument()
      expect(within(documento).getByText(/PDF · 0\.3 MB · adjuntado el 03\/12\/2026, 10:00 a\. m\./)).toBeInTheDocument()
      expect(within(documento).getByRole('link', { name: `Abrir documento ${ADJUNTO_RESPUESTA.nombre}` })).toHaveAttribute(
        'href',
        enlaceDelDocumento('e1', ADJUNTO_RESPUESTA.id),
      )
      expect(within(documento).getByText('Huella SHA-256 del documento')).toBeInTheDocument()
      expect(within(documento).getByText(HUELLA)).toBeInTheDocument()
      expect(within(documento).queryByText(ADJUNTO_SOLICITUD.nombre)).not.toBeInTheDocument()
    })

    it('si se reemplazó la respuesta muestra la última adjuntada, que es la que se firma', async () => {
      const anterior = { ...ADJUNTO_RESPUESTA, id: 'ad0', nombre: 'respuesta-anterior.pdf', sha256: 'e'.repeat(64), subidoEn: '2026-12-02T15:00:00Z' }
      mostrar(() => expedienteParaAprobacion({ adjuntos: [ADJUNTO_SOLICITUD, anterior, ADJUNTO_RESPUESTA] }))

      const documento = await screen.findByRole('region', { name: 'Documento resultado' })
      expect(within(documento).getByText(ADJUNTO_RESPUESTA.nombre)).toBeInTheDocument()
      expect(within(documento).queryByText('respuesta-anterior.pdf')).not.toBeInTheDocument()
    })

    it('la decisión empieza en aprobar, sin motivo, y explica que es una firma electrónica simple', async () => {
      mostrar()

      const decision = within(await screen.findByRole('group', { name: '¿Qué resuelve?' }))
      expect(decision.getByRole('radio', { name: 'Aprobar' })).toBeChecked()
      expect(decision.getByRole('radio', { name: 'Denegar' })).not.toBeChecked()
      expect(screen.queryByLabelText('Motivo de la denegación')).not.toBeInTheDocument()
      expect(screen.getByText(/Al firmar quedan registrados quién resolvió, cuándo y la huella SHA-256 del documento\./)).toBeInTheDocument()
      expect(screen.getByText(/Es una firma electrónica simple, no una firma digital con certificado acreditado\./)).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Firmar y resolver' })).toBeEnabled()
    })

    it('aprobar envía la decisión con la versión que vio el director y sin motivo', async () => {
      const usuario = userEvent.setup()
      const api = mostrar()

      await usuario.click(await screen.findByRole('button', { name: 'Firmar y resolver' }))

      expect(await api.cuerpoDe(RESOLVER)).toEqual({ versionEsperada: 5, resultado: 'aprobado' })
    })
  })

  describe('denegando', () => {
    it('al elegir denegar pide el motivo, de hasta 500 caracteres, y dice que el administrado lo leerá', async () => {
      const usuario = userEvent.setup()
      mostrar()

      await elegirDenegar(usuario)

      const motivo = screen.getByLabelText('Motivo de la denegación')
      expect(motivo).toHaveAttribute('maxlength', '500')
      expect(motivo).toHaveAccessibleDescription('El administrado leerá este motivo en su notificación.')
    })

    it('envía el motivo sin los espacios de los extremos', async () => {
      const usuario = userEvent.setup()
      const api = mostrar()

      await elegirDenegar(usuario)
      await usuario.type(screen.getByLabelText('Motivo de la denegación'), '  Las notas de 5.º de primaria no están regularizadas.  ')
      await usuario.click(screen.getByRole('button', { name: 'Firmar y resolver' }))

      expect(await api.cuerpoDe(RESOLVER)).toEqual({
        versionEsperada: 5,
        resultado: 'denegado',
        motivo: 'Las notas de 5.º de primaria no están regularizadas.',
      })
    })

    it('volver a aprobar quita el motivo y no lo envía', async () => {
      const usuario = userEvent.setup()
      const api = mostrar()

      await elegirDenegar(usuario)
      await usuario.type(screen.getByLabelText('Motivo de la denegación'), 'Un motivo')
      await usuario.click(screen.getByRole('radio', { name: 'Aprobar' }))
      await usuario.click(screen.getByRole('button', { name: 'Firmar y resolver' }))

      expect(screen.queryByLabelText('Motivo de la denegación')).not.toBeInTheDocument()
      expect(await api.cuerpoDe(RESOLVER)).toEqual({ versionEsperada: 5, resultado: 'aprobado' })
    })
  })

  describe('error sin motivo', () => {
    it('sin motivo no firma y deja el foco en el campo con el mensaje (RNF-16)', async () => {
      const usuario = userEvent.setup()
      const api = mostrar()

      await elegirDenegar(usuario)
      await usuario.click(screen.getByRole('button', { name: 'Firmar y resolver' }))

      const motivo = screen.getByLabelText('Motivo de la denegación')
      expect(motivo).toHaveFocus()
      expect(motivo).toHaveAttribute('aria-invalid', 'true')
      expect(motivo).toHaveAccessibleDescription('El administrado leerá este motivo en su notificación. Escriba el motivo de la denegación.')
      expect(api.veces(RESOLVER)).toBe(0)
    })

    it('un motivo de solo espacios cuenta como vacío', async () => {
      const usuario = userEvent.setup()
      const api = mostrar()

      await elegirDenegar(usuario)
      await usuario.type(screen.getByLabelText('Motivo de la denegación'), '    ')
      await usuario.click(screen.getByRole('button', { name: 'Firmar y resolver' }))

      expect(screen.getByText('Escriba el motivo de la denegación.')).toBeInTheDocument()
      expect(api.veces(RESOLVER)).toBe(0)
    })

    it('al escribir el motivo el mensaje desaparece', async () => {
      const usuario = userEvent.setup()
      mostrar()

      await elegirDenegar(usuario)
      await usuario.click(screen.getByRole('button', { name: 'Firmar y resolver' }))
      await usuario.type(screen.getByLabelText('Motivo de la denegación'), 'L')

      expect(screen.queryByText('Escriba el motivo de la denegación.')).not.toBeInTheDocument()
    })
  })

  describe('decisiones del director (T499, FR-312, FR-325)', () => {
    it('ofrece «Firmar y resolver», «Devolver al área anterior» y «Pedir complemento», con un solo botón principal', async () => {
      mostrar()

      const firmar = await screen.findByRole('button', { name: 'Firmar y resolver' })
      expect(firmar).toHaveClass('bg-lacre')
      const devolver = screen.getByRole('button', { name: 'Devolver al área anterior' })
      expect(devolver).toHaveClass('boton-devolucion')
      expect(screen.getByRole('button', { name: 'Pedir complemento' })).not.toHaveClass('bg-lacre')
    })

    it('«Devolver al área anterior» exige el motivo y devuelve para corregir', async () => {
      const usuario = userEvent.setup()
      const api = mostrar()

      await usuario.click(await screen.findByRole('button', { name: 'Devolver al área anterior' }))
      const dialogo = within(await screen.findByRole('dialog', { name: 'Devolver al área anterior' }))
      await usuario.click(dialogo.getByRole('button', { name: 'Devolver' }))
      expect(await dialogo.findByText('Escriba el motivo con al menos 3 letras.')).toBeInTheDocument()
      expect(api.veces(DEVOLVER)).toBe(0)

      await usuario.type(dialogo.getByLabelText('Motivo'), 'Falta la nota de 5.º.')
      await usuario.click(dialogo.getByRole('button', { name: 'Devolver' }))

      expect(await api.cuerpoDe(DEVOLVER)).toEqual({ versionEsperada: 5, motivo: 'Falta la nota de 5.º.', tipo: 'correccion' })
    })

    it('«Pedir complemento» pide el motivo y lo envía como complemento', async () => {
      const usuario = userEvent.setup()
      const api = mostrar()

      await usuario.click(await screen.findByRole('button', { name: 'Pedir complemento' }))
      const dialogo = within(await screen.findByRole('dialog', { name: 'Pedir complemento' }))
      await usuario.type(dialogo.getByLabelText('Motivo'), 'Falta el informe de Tesorería.')
      await usuario.click(dialogo.getByRole('button', { name: 'Enviar el pedido' }))

      expect(await api.cuerpoDe(DEVOLVER)).toEqual({ versionEsperada: 5, motivo: 'Falta el informe de Tesorería.', tipo: 'complemento' })
    })
  })

  describe('sin documento', () => {
    it('sin documento de respuesta no ofrece firmar y explica que hay que devolverlo al área que lo envió', async () => {
      mostrar(() => expedienteParaAprobacion({ adjuntos: [ADJUNTO_SOLICITUD] }))

      const alerta = await screen.findByRole('alert')
      expect(alerta).toHaveTextContent('No se puede firmar todavía')
      expect(alerta).toHaveTextContent(
        'Falta el documento de respuesta. Devuelva el expediente a Secretaría para que lo adjunte. Sin documento no se puede aprobar ni denegar.',
      )
      expect(screen.queryByRole('button', { name: 'Firmar y resolver' })).not.toBeInTheDocument()
      expect(screen.queryByRole('group', { name: '¿Qué resuelve?' })).not.toBeInTheDocument()
    })

    it('«Devolver a Secretaría» pide el motivo, devuelve con la versión que vio y vuelve a la bandeja', async () => {
      const usuario = userEvent.setup()
      const api = mostrar(() => expedienteParaAprobacion({ adjuntos: [ADJUNTO_SOLICITUD] }))

      await usuario.click(await screen.findByRole('button', { name: 'Devolver a Secretaría' }))
      const dialogo = within(await screen.findByRole('dialog', { name: 'Devolver a Secretaría' }))
      await usuario.type(dialogo.getByLabelText('Motivo'), 'Falta adjuntar el certificado.')
      await usuario.click(dialogo.getByRole('button', { name: 'Devolver' }))

      expect(await api.cuerpoDe(DEVOLVER)).toEqual({ versionEsperada: 5, motivo: 'Falta adjuntar el certificado.', tipo: 'correccion' })
    })

    it('si la API responde que falta el documento, muestra el mismo aviso y ya no ofrece firmar', async () => {
      const usuario = userEvent.setup()
      mostrar(undefined, { [RESOLVER]: () => problema(422, 'documento_de_respuesta_requerido') })

      await usuario.click(await screen.findByRole('button', { name: 'Firmar y resolver' }))

      expect(await screen.findByText('No se puede firmar todavía')).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Devolver a Secretaría' })).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'Firmar y resolver' })).not.toBeInTheDocument()
    })
  })

  describe('firmando', () => {
    it('mientras firma deshabilita el botón para que un doble clic no firme dos veces', async () => {
      const usuario = userEvent.setup()
      const api = mostrar(undefined, { [RESOLVER]: () => new Promise<Response>(() => undefined) })

      await usuario.click(await screen.findByRole('button', { name: 'Firmar y resolver' }))

      const boton = await screen.findByRole('button', { name: 'Firmando…' })
      expect(boton).toBeDisabled()
      expect(boton).toHaveAttribute('aria-busy', 'true')
      expect(api.veces(RESOLVER)).toBe(1)
    })
  })

  describe('éxito', () => {
    it('dice que quedó resuelto y firmado, con el foco en el mensaje, y muestra la firma comprobada', async () => {
      const usuario = userEvent.setup()
      mostrar()

      await usuario.click(await screen.findByRole('button', { name: 'Firmar y resolver' }))

      const titulo = await screen.findByRole('heading', { name: 'Resuelto y firmado' })
      expect(titulo).toHaveFocus()
      expect(screen.getByRole('status')).toHaveTextContent('El expediente quedó resuelto (aprobado). Ya se puede notificar al administrado.')
      expect(datosDe(screen.getByRole('region', { name: 'Firma electrónica simple' }))).toEqual([
        ['Firmó', 'Jorge Palomino Ccori, Dirección'],
        ['Cuándo', '04/12/2026, 10:12 a. m.'],
        ['Resultado', 'Aprobado'],
        ['Huella SHA-256', HUELLA],
        ['Verificación', 'El documento guardado coincide con la firma'],
      ])
      expect(screen.queryByRole('button', { name: 'Firmar y resolver' })).not.toBeInTheDocument()
    })

    it('ofrece volver a la bandeja como acción principal y la hoja de ruta como secundaria', async () => {
      const usuario = userEvent.setup()
      mostrar()

      await usuario.click(await screen.findByRole('button', { name: 'Firmar y resolver' }))

      await screen.findByRole('heading', { name: 'Resuelto y firmado' })
      const acciones = screen.getAllByRole('link', { name: 'Volver a mi bandeja' })
      const principal = acciones.find((enlace) => enlace.className.includes('bg-lacre'))
      expect(principal).toHaveAttribute('href', '/institucion/bandeja')
      expect(screen.getByRole('link', { name: 'Ver la hoja de ruta' })).toHaveAttribute('href', '/institucion/expedientes/e1')
      expect(document.querySelectorAll('.bg-lacre')).toHaveLength(1)
    })

    it('una denegación lo dice en el mensaje y en el resultado de la firma', async () => {
      const usuario = userEvent.setup()
      mostrar(undefined, { [RESOLVER]: () => Response.json(expedienteResuelto({ firma: { ...FIRMA, resultado: 'denegado' } })) })

      await elegirDenegar(usuario)
      await usuario.type(screen.getByLabelText('Motivo de la denegación'), 'Las notas no están regularizadas.')
      await usuario.click(screen.getByRole('button', { name: 'Firmar y resolver' }))

      expect(await screen.findByRole('status')).toHaveTextContent('El expediente quedó resuelto (denegado).')
      expect(datosDe(screen.getByRole('region', { name: 'Firma electrónica simple' }))).toContainEqual(['Resultado', 'Denegado'])
    })
  })

  describe('posible alteración', () => {
    it('si el documento guardado ya no coincide lo advierte con las dos huellas y no ofrece nada más que la hoja de ruta', async () => {
      mostrar(() => expedienteResuelto({ firma: { ...FIRMA, documentoIntegro: false, sha256Actual: OTRA_HUELLA } }))

      const alerta = await screen.findByRole('alert')
      expect(alerta).toHaveTextContent('Posible alteración del documento')
      expect(alerta).toHaveTextContent(
        'El documento guardado ya no coincide con la huella registrada en la firma. Puede haber sido modificado. El hecho quedó registrado en la auditoría. No use este documento y avise a la administración de la institución.',
      )
      expect(datosDe(screen.getByRole('region', { name: 'Firma electrónica simple' }))).toEqual([
        ['Firmó', 'Jorge Palomino Ccori, Dirección'],
        ['Cuándo', '04/12/2026, 10:12 a. m.'],
        ['Resultado', 'Aprobado'],
        ['Huella firmada', HUELLA],
        ['Huella actual', OTRA_HUELLA],
      ])
      expect(screen.getByRole('link', { name: 'Ver la hoja de ruta' })).toHaveAttribute('href', '/institucion/expedientes/e1')
      expect(screen.queryByText('Resuelto y firmado')).not.toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'Firmar y resolver' })).not.toBeInTheDocument()
    })

    it('si el documento ya no está guardado lo dice en lugar de la huella actual', async () => {
      mostrar(() => expedienteResuelto({ firma: { ...FIRMA, documentoIntegro: false, sha256Actual: undefined } }))

      await screen.findByRole('alert')
      expect(datosDe(screen.getByRole('region', { name: 'Firma electrónica simple' }))).toContainEqual([
        'Huella actual',
        'No se encontró el documento guardado',
      ])
    })
  })

  describe('después de firmar', () => {
    it('al abrir un expediente ya firmado muestra la firma comprobada sin el mensaje de éxito ni el formulario', async () => {
      mostrar(() => expedienteResuelto())

      const firma = await screen.findByRole('region', { name: 'Firma electrónica simple' })
      expect(datosDe(firma)).toContainEqual(['Verificación', 'El documento guardado coincide con la firma'])
      expect(screen.queryByRole('status')).not.toBeInTheDocument()
      expect(screen.queryByRole('alert')).not.toBeInTheDocument()
      expect(screen.queryByRole('group', { name: '¿Qué resuelve?' })).not.toBeInTheDocument()
      expect(screen.getByRole('link', { name: 'Ver la hoja de ruta' })).toHaveAttribute('href', '/institucion/expedientes/e1')
    })

    it('un expediente que no está para aprobación ni firmado lo dice y lleva al expediente', async () => {
      mostrar(() => expedienteParaAprobacion({ estado: 'en_atencion', accionesPermitidas: [] }))

      expect(await screen.findByRole('heading', { level: 1, name: 'Este expediente no está para aprobación' })).toBeInTheDocument()
      expect(screen.getByRole('link', { name: 'Ver el expediente' })).toHaveAttribute('href', '/institucion/expedientes/e1')
      expect(screen.queryByRole('button', { name: 'Firmar y resolver' })).not.toBeInTheDocument()
    })
  })

  describe('errores', () => {
    it('si otra persona cambió el expediente muestra el mensaje con el foco y «Actualizar» vuelve a cargarlo', async () => {
      const usuario = userEvent.setup()
      const api = mostrar(undefined, { [RESOLVER]: () => problema(409, 'conflicto_de_estado') })

      await usuario.click(await screen.findByRole('button', { name: 'Firmar y resolver' }))

      const alerta = await screen.findByRole('alert')
      expect(alerta).toHaveTextContent('Otra persona cambió este expediente mientras usted lo revisaba.')
      expect(alerta).toHaveFocus()
      await usuario.click(screen.getByRole('button', { name: 'Actualizar' }))
      await waitFor(() => expect(api.veces(OBTENER)).toBe(2))
    })

    it('el expediente propio queda bloqueado', async () => {
      mostrar(undefined, { [OBTENER]: () => problema(403, 'expediente_propio') })

      expect(await screen.findByRole('heading', { level: 1, name: 'No puede gestionar este expediente' })).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'Firmar y resolver' })).not.toBeInTheDocument()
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

  describe('escritorio (RNF-31)', () => {
    it('tiene un solo ancho de contenido de 65 rem, con el documento y la decisión en dos columnas', async () => {
      mostrar()

      await screen.findByRole('heading', { level: 1, name: 'Aprobar o denegar y firmar' })
      const anchos = document.querySelectorAll('[data-ancho]')
      expect(anchos).toHaveLength(1)
      expect(anchos[0]).toHaveClass('lg:max-w-[65rem]')
      expect(screen.getByRole('region', { name: 'Documento resultado' }).parentElement).toHaveClass('lg:grid-cols-2')
    })

    it('ningún botón ni enlace con forma de botón ocupa todo el ancho y hay una sola acción principal', async () => {
      mostrar()

      await screen.findByRole('button', { name: 'Firmar y resolver' })
      for (const control of [...screen.getAllByRole('button'), ...screen.getAllByRole('link')]) {
        expect(control.className).not.toMatch(/(^|\s)w-full(\s|$)/)
      }
      expect(document.querySelectorAll('.bg-lacre')).toHaveLength(1)
    })

    it('las huellas largas se parten para no desbordar la columna', async () => {
      mostrar()

      expect(await screen.findByText(HUELLA)).toHaveClass('break-all')
    })
  })
})
