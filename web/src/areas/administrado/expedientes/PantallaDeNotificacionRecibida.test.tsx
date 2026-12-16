import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeNotificacionRecibida } from './PantallaDeNotificacionRecibida'

const ABRIR = 'POST /casilla/notificaciones/n1/abrir'

const DOCUMENTO = {
  id: 'ad3',
  rol: 'respuesta',
  nombre: 'Respuesta_2026-000102.pdf',
  tipoContenido: 'pdf',
  tamanoBytes: 86_016,
  sha256: 'c'.repeat(64),
  subidoEn: '2026-12-03T15:00:00Z',
}

/** La notificación de la respuesta como la entrega `abrirNotificacion` (enmienda 23, FR-248 a FR-251). */
function respuesta(cambios: Record<string, unknown> = {}) {
  return {
    id: 'n1',
    tipo: 'respuesta',
    titulo: 'Respuesta del expediente 2026-000102',
    numeroExpediente: '2026-000102',
    expedienteId: 'e102',
    resultado: 'aprobado',
    adjunto: DOCUMENTO,
    constanciaId: 'c9',
    depositadaEn: '2026-12-04T16:42:00Z',
    surteEfectoEn: '2026-12-04T16:42:00Z',
    primeraLecturaEn: '2026-12-04T17:05:00Z',
    plazoConfirmacionHasta: '2026-12-11T16:42:00Z',
    diasHabilesRestantes: 5,
    avisoCorreo: 'enviado',
    avisoSms: 'enviado',
    ...cambios,
  }
}

function mostrar(notificacion: () => object = () => respuesta(), respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({ [ABRIR]: () => Response.json(notificacion()), ...respuestas })
  renderizar(<PantallaDeNotificacionRecibida cliente={api.cliente} notificacionId="n1" />, { ruta: '/casilla/notificaciones/n1' })
  return api
}

/** Pares de etiqueta y valor de una lista de datos dentro de la región indicada. */
function datosDe(region: HTMLElement): [string, string][] {
  return [...region.querySelectorAll('dt')].map((etiqueta) => [etiqueta.textContent ?? '', etiqueta.nextElementSibling?.textContent ?? ''])
}

/**
 * Pantalla 47 (T446, bloque B de la enmienda 23; FR-248, FR-250, FR-251, PA-12, RNF-16, RNF-31): la respuesta notificada en la casilla,
 * con los estados del prototipo `NotificacionRecibida` (aprobada, denegada, fuera del horario, cargando y error). Abrirla registra la
 * lectura sin ningún botón de confirmación.
 */
describe('PantallaDeNotificacionRecibida (pantalla 47)', () => {
  it('mientras abre la notificación avisa con un estado ocupado', () => {
    mostrar(undefined, { [ABRIR]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true')
    expect(screen.getByRole('status')).toHaveTextContent('Cargando, un momento…')
  })

  it('al entrar registra la lectura una sola vez, sin botón para confirmar (PA-12)', async () => {
    const api = mostrar()

    await screen.findByRole('heading', { level: 1, name: 'Respuesta del expediente 2026-000102' })
    expect(api.veces(ABRIR)).toBe(1)
    expect(screen.queryByRole('button', { name: /[Cc]onfirm/ })).not.toBeInTheDocument()
    expect(screen.getByText('Su lectura se registra automáticamente. No necesita confirmar nada.')).toBeInTheDocument()
  })

  describe('aprobada', () => {
    it('dice que el trámite fue aprobado y ofrece descargar la respuesta firmada en la misma pestaña', async () => {
      mostrar()

      expect(await screen.findByText('Su trámite fue aprobado. La respuesta de la institución está disponible para descargar.')).toBeInTheDocument()
      const documento = screen.getByRole('link', { name: `Descargar documento ${DOCUMENTO.nombre}` })
      expect(documento.getAttribute('href')).toMatch(/\/expedientes\/e102\/adjuntos\/ad3\/contenido$/)
      expect(documento).not.toHaveAttribute('target')
      expect(screen.getByText('PDF · 0.1 MB · firmado electrónicamente')).toBeInTheDocument()
    })

    it('muestra la constancia de notificación con el depósito, el efecto, la lectura, el plazo y los avisos, sin dos puntos', async () => {
      mostrar()

      const constancia = await screen.findByRole('region', { name: 'Constancia de notificación' })
      expect(datosDe(constancia)).toEqual([
        ['Depositada', '04/12/2026 a las 11:42 a. m.'],
        ['Surte efecto', '04/12/2026 a las 11:42 a. m.'],
        ['Su lectura', 'Registrada el 04/12/2026 a las 12:05 p. m.'],
        ['Plazo para abrir la notificación', '5 días hábiles, hasta el 11/12/2026. Quedan 5 días hábiles.'],
        ['Avisos', 'Correo enviado · SMS enviado'],
      ])
      expect(document.body.textContent ?? '').not.toMatch(/[A-Za-zÁÉÍÓÚáéíóúñ»]:\s/)
    })

    it('con un solo día hábil restante lo dice en singular', async () => {
      mostrar(() => respuesta({ diasHabilesRestantes: 1 }))

      const constancia = await screen.findByRole('region', { name: 'Constancia de notificación' })
      expect(datosDe(constancia)).toContainEqual(['Plazo para abrir la notificación', '5 días hábiles, hasta el 11/12/2026. Queda 1 día hábil.'])
    })

    it('sin celular los avisos solo mencionan el correo', async () => {
      const { avisoSms: _sms, ...sinSms } = respuesta()
      mostrar(() => sinSms)

      const constancia = await screen.findByRole('region', { name: 'Constancia de notificación' })
      expect(datosDe(constancia)).toContainEqual(['Avisos', 'Correo enviado'])
    })

    it('lleva a la constancia de notificación (pantalla 48) y de vuelta a la casilla', async () => {
      mostrar()

      expect(await screen.findByRole('link', { name: 'Ver la constancia de notificación' })).toHaveAttribute('href', '/constancias/c9')
      expect(screen.getByRole('link', { name: 'Volver a mi casilla' })).toHaveAttribute('href', '/casilla')
    })
  })

  describe('denegada', () => {
    it('dice que fue denegado con el motivo y sin la frase del reembolso', async () => {
      mostrar(() => respuesta({ resultado: 'denegado', motivoDenegacion: 'La matrícula del estudiante aún no fue regularizada.' }))

      expect(await screen.findByText('Su trámite fue denegado.')).toBeInTheDocument()
      const motivo = screen.getByRole('region', { name: 'Motivo de la denegación' })
      expect(within(motivo).getByText('«La matrícula del estudiante aún no fue regularizada.»')).toBeInTheDocument()
      expect(document.body).not.toHaveTextContent(/reembolso/i)
      expect(document.body).not.toHaveTextContent(/Motivo:/)
    })

    it('una aprobada no muestra motivo', async () => {
      mostrar()

      await screen.findByText(/Su trámite fue aprobado/)
      expect(screen.queryByRole('region', { name: 'Motivo de la denegación' })).not.toBeInTheDocument()
    })
  })

  describe('fuera del horario', () => {
    it('explica que surte efecto a primera hora del siguiente día hábil', async () => {
      mostrar(() => respuesta({ depositadaEn: '2026-12-04T23:40:00Z', surteEfectoEn: '2026-12-07T13:00:00Z' }))

      expect(
        await screen.findByText(
          'Se depositó fuera del horario de atención, por eso la notificación surte efecto a primera hora del siguiente día hábil (Ley 31736).',
        ),
      ).toBeInTheDocument()
      const constancia = screen.getByRole('region', { name: 'Constancia de notificación' })
      expect(datosDe(constancia)).toContainEqual(['Surte efecto', '07/12/2026 a las 8:00 a. m.'])
    })

    it('dentro del horario no lo menciona', async () => {
      mostrar()

      await screen.findByRole('region', { name: 'Constancia de notificación' })
      expect(screen.queryByText(/fuera del horario/)).not.toBeInTheDocument()
    })
  })

  describe('error', () => {
    it('sin conexión lo explica, dice que la notificación sigue en la casilla y deja intentarlo de nuevo', async () => {
      const usuario = userEvent.setup()
      let intento = 0
      const api = mostrar(undefined, {
        [ABRIR]: () => (++intento === 1 ? Promise.reject(new TypeError('Failed to fetch')) : Response.json(respuesta())),
      })

      expect(await screen.findByRole('heading', { name: 'No pudimos abrir la notificación' })).toBeInTheDocument()
      expect(screen.getByText('Revise su conexión e inténtelo de nuevo. La notificación sigue en su casilla.')).toBeInTheDocument()
      await usuario.click(screen.getByRole('button', { name: 'Intentar de nuevo' }))

      expect(await screen.findByRole('heading', { level: 1, name: 'Respuesta del expediente 2026-000102' })).toBeInTheDocument()
      await waitFor(() => expect(api.veces(ABRIR)).toBe(2))
    })

    it('una notificación que no existe o no es suya lo dice y lleva a la casilla', async () => {
      mostrar(undefined, { [ABRIR]: () => problema(404, 'no_encontrado') })

      expect(await screen.findByRole('heading', { name: 'No encontramos esta notificación' })).toBeInTheDocument()
      expect(screen.getByRole('link', { name: 'Ir a mi casilla' })).toHaveAttribute('href', '/casilla')
      expect(screen.queryByRole('button', { name: 'Intentar de nuevo' })).not.toBeInTheDocument()
    })
  })

  it('en escritorio tiene un solo ancho de contenido y ningún control ocupa todo el ancho (RNF-31)', async () => {
    mostrar()

    await screen.findByRole('heading', { level: 1, name: 'Respuesta del expediente 2026-000102' })
    const anchos = document.querySelectorAll('[data-ancho]')
    expect(anchos).toHaveLength(1)
    expect(anchos[0]).toHaveClass('lg:max-w-[45rem]')
    for (const control of [...screen.queryAllByRole('button'), ...screen.getAllByRole('link')]) {
      expect(control.className).not.toMatch(/(^|\s)w-full(\s|$)/)
    }
  })
})
