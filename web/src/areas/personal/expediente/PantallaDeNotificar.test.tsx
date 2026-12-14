import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import {
  ADJUNTO_RESPUESTA,
  expedienteNotificado,
  expedienteParaAprobacion,
  expedienteParaNotificar,
  FIRMA,
  NOTIFICACION,
  NOTIFICACION_CON_SMS,
  NOTIFICACION_PREVISTA,
  NOTIFICACION_PREVISTA_CON_SMS,
  NOTIFICACION_PREVISTA_FUERA_DEL_HORARIO,
} from '../datosDePrueba'
import { enlaceDelDocumento } from './comunes'
import { PantallaDeNotificar } from './PantallaDeNotificar'

const OBTENER = 'GET /gestion/expedientes/e1'
const NOTIFICAR = 'POST /gestion/expedientes/e1/notificar'

function mostrar(expediente: () => object = () => expedienteParaNotificar(), respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [OBTENER]: () => Response.json(expediente()),
    [NOTIFICAR]: () => Response.json(expedienteNotificado()),
    ...respuestas,
  })
  renderizar(<PantallaDeNotificar cliente={api.cliente} expedienteId="e1" />, { ruta: '/institucion/expedientes/e1/notificar' })
  return api
}

/** Pares de etiqueta y valor de una lista de datos dentro de la región indicada. */
function datosDe(region: HTMLElement): [string, string][] {
  return [...region.querySelectorAll('dt')].map((etiqueta) => [etiqueta.textContent ?? '', etiqueta.nextElementSibling?.textContent ?? ''])
}

async function notificar(usuario: ReturnType<typeof userEvent.setup>) {
  await usuario.click(await screen.findByRole('button', { name: 'Notificar al administrado' }))
}

/** Ningún texto con dos puntos en medio, como «Resultado: aprobado»; las horas (11:40) sí los llevan. */
function sinDosPuntosEnMedio() {
  expect(document.body.textContent ?? '').not.toMatch(/[A-Za-zÁÉÍÓÚáéíóúñ»]:\s/)
}

/**
 * Pantalla 59 (T446, bloque B de la enmienda 23; FR-248 a FR-251, FR-303 a FR-306, RNF-16, RNF-31): notificar la respuesta en la
 * casilla del solicitante, con los estados del prototipo `Notificar` (dentro y fuera del horario, enviando, éxito, aviso no
 * entregado y error de conexión) y el `409 documento_alterado`.
 */
describe('PantallaDeNotificar (pantalla 59)', () => {
  it('mientras carga avisa con un estado ocupado', () => {
    mostrar(undefined, { [OBTENER]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true')
  })

  it('si el expediente no existe lo dice con el camino de vuelta a la bandeja', async () => {
    mostrar(undefined, { [OBTENER]: () => problema(404, 'no_encontrado') })

    expect(await screen.findByRole('heading', { level: 1, name: 'No encontramos este expediente' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Volver a la bandeja' })).toHaveAttribute('href', '/institucion/bandeja')
  })

  describe('dentro del horario', () => {
    it('explica qué hará y ofrece volver al expediente', async () => {
      mostrar()

      expect(await screen.findByRole('heading', { level: 1, name: 'Notificar la respuesta' })).toBeInTheDocument()
      expect(screen.getByText('El administrado la recibirá en su casilla electrónica con su constancia.')).toBeInTheDocument()
      expect(screen.getByRole('link', { name: 'Volver al expediente' })).toHaveAttribute('href', '/institucion/expedientes/e1')
    })

    it('muestra la respuesta que se depositará sin dos puntos, con el resultado firmado y el documento', async () => {
      mostrar()

      const respuesta = await screen.findByRole('region', { name: 'Respuesta que se depositará' })
      expect(datosDe(respuesta)).toEqual([
        ['Expediente', '2026-000007'],
        ['Trámite', 'Constancia de estudios'],
        ['Solicitante', 'Rosa Mendoza'],
        ['Estudiante', 'Luis Quispe Ramos'],
        ['Resultado', 'Aprobado, firmado el 04/12/2026 a las 10:12 a. m.'],
        ['Documento', ADJUNTO_RESPUESTA.nombre],
      ])
      expect(within(respuesta).getByText('2026-000007')).toHaveClass('whitespace-nowrap')
      sinDosPuntosEnMedio()
    })

    it('el documento se abre en la misma pestaña (FR-289)', async () => {
      mostrar()

      const enlace = await screen.findByRole('link', { name: ADJUNTO_RESPUESTA.nombre })
      expect(enlace).toHaveAttribute('href', enlaceDelDocumento('e1', ADJUNTO_RESPUESTA.id))
      expect(enlace).not.toHaveAttribute('target')
    })

    it('un trámite propio no repite a la persona como estudiante', async () => {
      const base = expedienteParaNotificar()
      mostrar(() => ({ ...base, beneficiario: { ...base.beneficiario, nombres: 'Rosa Mendoza', relacion: 'propio' } }))

      const respuesta = await screen.findByRole('region', { name: 'Respuesta que se depositará' })
      expect(datosDe(respuesta).map(([etiqueta]) => etiqueta)).not.toContain('Estudiante')
    })

    it('una respuesta denegada lo dice en el resultado', async () => {
      mostrar(() => expedienteParaNotificar({ firma: { ...FIRMA, resultado: 'denegado' } }))

      const respuesta = await screen.findByRole('region', { name: 'Respuesta que se depositará' })
      expect(datosDe(respuesta)).toContainEqual(['Resultado', 'Denegado, firmado el 04/12/2026 a las 10:12 a. m.'])
    })

    it('dice que está dentro del horario y que surte efecto de inmediato, con la fecha que da la API', async () => {
      mostrar()

      const horario = await screen.findByRole('region', { name: 'Horario de notificación' })
      expect(horario).toHaveTextContent(
        'Está dentro del horario de atención. La notificación surte efecto de inmediato, el 04/12/2026 a las 11:40 a. m.',
      )
      // T506 (FR-251): no confirma nada; los cinco días hábiles son para abrir la notificación.
      expect(horario).toHaveTextContent('El administrado no necesita confirmar nada y dispone de 5 días hábiles para abrir la notificación. Su lectura se registra automáticamente.')
    })

    it('T505: ninguna frase termina en «a. m..» ni en «p. m..»', async () => {
      mostrar()

      await screen.findByRole('region', { name: 'Horario de notificación' })
      expect(document.body.textContent).not.toMatch(/[ap]\. m\.\./)
      expect(screen.getByRole('region', { name: 'Horario de notificación' }).textContent).toContain('el 04/12/2026 a las 11:40 a. m.')
    })

    it('con el canal SMS encendido y un celular verificado muestra los dos avisos con el correo y el celular ocultos', async () => {
      mostrar(() => expedienteParaNotificar({ notificacionPrevista: NOTIFICACION_PREVISTA_CON_SMS }))

      const avisos = await screen.findByRole('region', { name: 'Avisos al administrado' })
      expect(within(avisos).getAllByRole('listitem').map((aviso) => aviso.textContent)).toEqual([
        `Correo a ${NOTIFICACION_PREVISTA_CON_SMS.correoOculto}`,
        `SMS al ${NOTIFICACION_PREVISTA_CON_SMS.celularOculto}`,
      ])
      expect(avisos).toHaveTextContent('La Ley 31736 exige los dos avisos para que la notificación sea válida.')
    })

    it('sin celular anunciado dice que el aviso sale solo por correo, sin culpar al solicitante (enmienda 30)', async () => {
      mostrar()

      const avisos = await screen.findByRole('region', { name: 'Avisos al administrado' })
      expect(within(avisos).getAllByRole('listitem').map((aviso) => aviso.textContent)).toEqual([`Correo a ${NOTIFICACION_PREVISTA.correoOculto}`])
      expect(avisos).toHaveTextContent('El aviso se enviará solo por correo.')
      expect(avisos).not.toHaveTextContent(/no registró|celular|SMS|Ley 31736/)
    })

    it('ofrece notificar como única acción principal y cancelar vuelve al expediente', async () => {
      mostrar()

      expect(await screen.findByRole('button', { name: 'Notificar al administrado' })).toBeEnabled()
      expect(screen.getByRole('link', { name: 'Cancelar' })).toHaveAttribute('href', '/institucion/expedientes/e1')
      expect(document.querySelectorAll('.bg-lacre')).toHaveLength(1)
    })
  })

  describe('fuera del horario', () => {
    it('dice que se deposita ahora pero surte efecto a primera hora del siguiente día hábil', async () => {
      mostrar(() => expedienteParaNotificar({ notificacionPrevista: NOTIFICACION_PREVISTA_FUERA_DEL_HORARIO }))

      const horario = await screen.findByRole('region', { name: 'Horario de notificación' })
      expect(horario).toHaveTextContent(
        'Está fuera del horario de atención. Se depositará ahora, pero surte efecto el 07/12/2026 a las 8:00 a. m. (Ley 31736).',
      )
      expect(horario).not.toHaveTextContent(/de inmediato/)
    })
  })

  describe('enviando', () => {
    it('envía la versión que vio la persona', async () => {
      const usuario = userEvent.setup()
      const api = mostrar()

      await notificar(usuario)

      expect(await api.cuerpoDe(NOTIFICAR)).toEqual({ versionEsperada: 6 })
    })

    it('mientras deposita lo dice en el botón, que queda ocupado', async () => {
      const usuario = userEvent.setup()
      mostrar(undefined, { [NOTIFICAR]: () => new Promise<Response>(() => undefined) })

      await notificar(usuario)

      const boton = await screen.findByRole('button', { name: 'Depositando en la casilla…' })
      expect(boton).toBeDisabled()
      expect(boton).toHaveAttribute('aria-busy', 'true')
    })
  })

  describe('éxito', () => {
    it('anuncia el depósito con el foco y muestra la constancia con su código, sin el botón de notificar', async () => {
      const usuario = userEvent.setup()
      mostrar()

      await notificar(usuario)

      const titulo = await screen.findByRole('heading', { name: 'Notificación depositada' })
      await waitFor(() => expect(titulo).toHaveFocus())
      expect(screen.getByText('La respuesta ya está en la casilla del administrado. El expediente pasó a «notificado».')).toBeInTheDocument()
      const constancia = screen.getByRole('region', { name: 'Constancia de notificación' })
      expect(datosDe(constancia)).toEqual([
        ['Depositada', '04/12/2026 a las 11:42 a. m.'],
        ['Surte efecto', '04/12/2026 a las 11:42 a. m.'],
        ['Código', 'W9ZD-4HTE-M6QA'],
        ['Lectura del administrado', 'Aún sin leer. Se registrará automáticamente.'],
        ['Aviso por correo', 'Por enviar'],
      ])
      expect(screen.queryByRole('button', { name: 'Notificar al administrado' })).not.toBeInTheDocument()
      expect(screen.getByRole('link', { name: 'Ver la hoja de ruta' })).toHaveAttribute('href', '/institucion/expedientes/e1')
      sinDosPuntosEnMedio()
    })

    it('al abrir un expediente ya notificado muestra la notificación con la lectura y los avisos enviados', async () => {
      mostrar(() =>
        expedienteNotificado({
          notificacion: { ...NOTIFICACION_CON_SMS, primeraLecturaEn: '2026-12-04T17:05:00Z', avisoCorreo: 'enviado', avisoSms: 'enviado' },
        }),
      )

      const constancia = await screen.findByRole('region', { name: 'Constancia de notificación' })
      expect(datosDe(constancia)).toContainEqual(['Lectura del administrado', 'Leída el 04/12/2026 a las 12:05 p. m.'])
      expect(datosDe(constancia)).toContainEqual(['Aviso por correo', 'Enviado'])
      expect(datosDe(constancia)).toContainEqual(['Aviso por SMS', 'Enviado'])
      expect(screen.getByRole('heading', { name: 'Notificación depositada' })).not.toHaveFocus()
      expect(screen.queryByRole('button', { name: 'Notificar al administrado' })).not.toBeInTheDocument()
    })

    it('sin aviso por SMS la notificación no lo muestra (canal apagado, enmienda 30)', async () => {
      mostrar(() => expedienteNotificado({ notificacion: NOTIFICACION }))

      const constancia = await screen.findByRole('region', { name: 'Constancia de notificación' })
      expect(datosDe(constancia).map(([etiqueta]) => etiqueta)).not.toContain('Aviso por SMS')
      expect(constancia).not.toHaveTextContent(/SMS/)
    })
  })

  describe('aviso no entregado', () => {
    it('un SMS fallido se explica, el depósito se mantiene y no hay botón para reintentar (FR-306)', async () => {
      mostrar(() => expedienteNotificado({ notificacion: { ...NOTIFICACION_CON_SMS, avisoCorreo: 'enviado', avisoSms: 'fallido' } }))

      const aviso = await screen.findByText('Un aviso no se entregó')
      expect(aviso.parentElement).toHaveTextContent(
        'El aviso por SMS no se pudo entregar. El depósito se mantiene y el sistema reintentará el envío. Si no se entrega, comuníquese con el administrado por otro medio.',
      )
      expect(datosDe(screen.getByRole('region', { name: 'Constancia de notificación' }))).toContainEqual(['Aviso por SMS', 'No entregado'])
      expect(screen.queryByRole('button', { name: /[Rr]eintentar/ })).not.toBeInTheDocument()
    })

    it('si fallan los dos avisos lo dice de los dos', async () => {
      mostrar(() => expedienteNotificado({ notificacion: { ...NOTIFICACION_CON_SMS, avisoCorreo: 'fallido', avisoSms: 'fallido' } }))

      const aviso = await screen.findByText('Los avisos no se entregaron')
      expect(aviso.parentElement).toHaveTextContent('Los avisos por correo y por SMS no se pudieron entregar.')
    })

    it('con los avisos pendientes o enviados no muestra el aviso de entrega fallida', async () => {
      mostrar(() => expedienteNotificado())

      await screen.findByRole('region', { name: 'Constancia de notificación' })
      expect(screen.queryByText(/no se entregó|no se entregaron/)).not.toBeInTheDocument()
    })
  })

  describe('errores', () => {
    it('sin conexión explica que no se notificó nada y que el expediente sigue resuelto, y deja intentarlo de nuevo', async () => {
      const usuario = userEvent.setup()
      let intento = 0
      const api = mostrar(undefined, {
        [NOTIFICAR]: () => (++intento === 1 ? Promise.reject(new TypeError('Failed to fetch')) : Response.json(expedienteNotificado())),
      })

      await notificar(usuario)

      const titulo = await screen.findByText('No se pudo notificar')
      expect(titulo.parentElement).toHaveTextContent(
        'No pudimos depositar la respuesta por un problema de conexión. No se notificó nada y el expediente sigue «resuelto». Inténtelo de nuevo.',
      )
      await notificar(usuario)

      expect(await screen.findByRole('heading', { name: 'Notificación depositada' })).toBeInTheDocument()
      expect(api.veces(NOTIFICAR)).toBe(2)
    })

    it('409 documento_alterado explica la posible alteración, ya no ofrece notificar y lleva al expediente para devolverlo', async () => {
      const usuario = userEvent.setup()
      mostrar(undefined, { [NOTIFICAR]: () => problema(409, 'documento_alterado') })

      await notificar(usuario)

      expect(
        await screen.findByText('El documento firmado cambió después de la firma y no se puede notificar. Devuelva el expediente para que se vuelva a firmar.'),
      ).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'Notificar al administrado' })).not.toBeInTheDocument()
      expect(screen.getByRole('link', { name: 'Volver al expediente' })).toHaveAttribute('href', '/institucion/expedientes/e1')
    })

    it('si otra persona notificó antes lo explica y ofrece actualizar', async () => {
      const usuario = userEvent.setup()
      const api = mostrar(undefined, { [NOTIFICAR]: () => problema(409, 'conflicto_de_estado') })

      await notificar(usuario)

      expect(await screen.findByText('Otra persona cambió este expediente mientras usted lo revisaba. Actualice la pantalla y vuelva a intentarlo.')).toBeInTheDocument()
      await usuario.click(screen.getByRole('button', { name: 'Actualizar' }))

      await waitFor(() => expect(api.veces(OBTENER)).toBe(2))
    })

    it('403 sin_permiso usa su propio mensaje y no el de un problema inesperado', async () => {
      const usuario = userEvent.setup()
      mostrar(undefined, { [NOTIFICAR]: () => problema(403, 'sin_permiso') })

      await notificar(usuario)

      expect(await screen.findByText(/Su rol o su área no permiten esta acción/)).toBeInTheDocument()
      expect(screen.queryByText(/problema inesperado/)).not.toBeInTheDocument()
    })
  })

  it('un expediente que no está resuelto ni notificado lo explica y lleva al expediente', async () => {
    mostrar(() => expedienteParaAprobacion())

    expect(await screen.findByRole('heading', { level: 1, name: 'Este expediente no está para notificar' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ver el expediente' })).toHaveAttribute('href', '/institucion/expedientes/e1')
    expect(screen.queryByRole('button', { name: 'Notificar al administrado' })).not.toBeInTheDocument()
  })

  describe('escritorio (RNF-31)', () => {
    it('tiene un solo ancho de contenido y ningún control ocupa todo el ancho', async () => {
      mostrar()

      await screen.findByRole('button', { name: 'Notificar al administrado' })
      const anchos = document.querySelectorAll('[data-ancho]')
      expect(anchos).toHaveLength(1)
      expect(anchos[0]).toHaveClass('lg:max-w-[45rem]')
      for (const control of [...screen.getAllByRole('button'), ...screen.getAllByRole('link')]) {
        expect(control.className).not.toMatch(/(^|\s)w-full(\s|$)/)
      }
    })
  })
})
