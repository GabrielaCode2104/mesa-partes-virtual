import { screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { columnaDe, problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeSeguimiento } from './PantallaDeSeguimiento'

const OBTENER = 'GET /expedientes/e1'
const CONSTANCIAS = 'GET /expedientes/e1/constancias'
const ESTADO_DEL_PAGO = 'GET /expedientes/e1/pagos/estado'

const EXPEDIENTE = {
  id: 'e1',
  numero: '2026-000001',
  tramite: 'Constancia de estudios',
  estado: 'en_revision',
  paraBeneficiario: 'Luis Quispe Ramos',
  nota: 'Mesa de partes está revisando sus documentos.',
  actualizadoEn: '2026-12-01T15:00:00Z',
  presentadoEn: '2026-12-01T15:00:00Z',
  venceEn: '2026-12-04T22:00:00Z',
  plazoSuspendido: false,
  costo: '0.00',
  debePagar: false,
  avance: [
    { nombre: 'Presentado', estado: 'hecho' },
    { nombre: 'Revisión', estado: 'actual' },
    { nombre: 'Atención', estado: 'pendiente' },
    { nombre: 'Respuesta', estado: 'pendiente' },
  ],
}

const CONSTANCIA = {
  id: 'c1',
  tipo: 'presentacion',
  numeroExpediente: '2026-000001',
  emitidaEn: '2026-12-01T15:00:00Z',
  institucion: 'Colegio Los Andes',
  detalle: 'Constancia de estudios',
  codigo: 'ABCD-1234-EFGH',
  huella: 'a'.repeat(64),
}

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [OBTENER]: () => Response.json(EXPEDIENTE),
    [CONSTANCIAS]: () => Response.json({ constancias: [CONSTANCIA] }),
    ...respuestas,
  })
  renderizar(<PantallaDeSeguimiento cliente={api.cliente} expedienteId="e1" />, { ruta: '/expedientes/e1' })
  return api
}

/** Pantalla 45 (T245, FR-215, FR-233): seguimiento del expediente sin datos internos. */
describe('PantallaDeSeguimiento (pantalla 45)', () => {
  it('mientras carga avisa con un estado ocupado', () => {
    mostrar({ [OBTENER]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true')
  })

  it('muestra el número, el trámite, para quién es, el estado en lenguaje simple, la nota y el plazo', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { level: 1, name: 'Expediente 2026-000001' })).toBeInTheDocument()
    expect(screen.getByText('Constancia de estudios')).toBeInTheDocument()
    expect(screen.getByText('Para Luis Quispe Ramos')).toBeInTheDocument()
    expect(screen.getByText('En revisión')).toBeInTheDocument()
    expect(screen.getByText('Mesa de partes está revisando sus documentos.')).toBeInTheDocument()
    expect(screen.getByText(/Plazo de atención hasta el 04\/12\/2026/)).toBeInTheDocument()
  })

  it('en el escritorio los datos del expediente van a la izquierda y el avance, los pagos y las constancias a la derecha (T382, RNF-30)', async () => {
    mostrar()
    await screen.findByRole('heading', { level: 1, name: 'Expediente 2026-000001' })

    const izquierda = within(columnaDe('izquierda'))
    expect(izquierda.getByRole('heading', { level: 1, name: 'Expediente 2026-000001' })).toBeInTheDocument()
    expect(izquierda.getByText('En revisión')).toBeInTheDocument()
    expect(izquierda.queryByRole('heading', { name: 'Avance' })).not.toBeInTheDocument()

    const derecha = within(columnaDe('derecha'))
    expect(derecha.getByRole('heading', { name: 'Avance' })).toBeInTheDocument()
    expect(await derecha.findByRole('heading', { name: 'Constancias' })).toBeInTheDocument()
  })

  it('pendiente de pago ofrece pagar (pantalla 41, T274); en otro estado no', async () => {
    mostrar({ [OBTENER]: () => Response.json({ ...EXPEDIENTE, estado: 'pendiente_pago', venceEn: undefined }) })

    expect(await screen.findByRole('link', { name: 'Pagar ahora' })).toHaveAttribute('href', '/expedientes/e1/pagar')
  })

  it('con un pago en curso muestra el sello, la advertencia y «Continuar el pago» en lugar de «Pagar ahora» (T364, FR-278)', async () => {
    mostrar({ [OBTENER]: () => Response.json({ ...EXPEDIENTE, estado: 'pendiente_pago', venceEn: undefined, pagoEnCurso: true }) })

    expect(await screen.findByRole('link', { name: 'Continuar el pago' })).toHaveAttribute('href', '/expedientes/e1/pagar')
    expect(screen.getByText('Pago en curso')).toBeInTheDocument()
    expect(screen.getByText('Si ya pagó, espere la confirmación. No pague otra vez porque el cobro podría repetirse.')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Pagar ahora' })).not.toBeInTheDocument()
  })

  it('pendiente de pago sin pago en curso no muestra la advertencia', async () => {
    mostrar({ [OBTENER]: () => Response.json({ ...EXPEDIENTE, estado: 'pendiente_pago', venceEn: undefined, pagoEnCurso: false }) })

    await screen.findByRole('link', { name: 'Pagar ahora' })
    expect(screen.queryByText('Pago en curso')).not.toBeInTheDocument()
    expect(screen.queryByText(/No pague otra vez/)).not.toBeInTheDocument()
  })

  it('con costo muestra el historial de intentos de pago en oraciones, del más reciente al más antiguo (T370, FR-284)', async () => {
    const intentos = [
      { estado: 'aprobado', ocurridoEn: '2026-12-03T20:52:00Z' },
      { estado: 'pendiente', ocurridoEn: '2026-12-03T20:45:00Z' },
      { estado: 'rechazado', ocurridoEn: '2026-12-03T20:39:00Z', motivoRechazo: 'El banco emisor rechazó el pago.' },
    ]
    mostrar({
      [OBTENER]: () => Response.json({ ...EXPEDIENTE, costo: '15.00' }),
      [ESTADO_DEL_PAGO]: () => Response.json({ estado: 'aprobado', expedienteEstado: 'en_revision', intentos }),
    })

    const historial = await screen.findByRole('list', { name: 'Historial de pagos' })
    const lineas = within(historial).getAllByRole('listitem').map((linea) => linea.textContent)
    expect(lineas).toEqual([
      'Pago aprobado el 03/12/2026 a las 3:52 p. m.',
      'Pago iniciado el 03/12/2026 a las 3:45 p. m. No se completó.',
      'Pago rechazado el 03/12/2026 a las 3:39 p. m. El banco emisor rechazó el pago.',
    ])
  })

  it('el intento pendiente que es el último dice que aún no se confirma', async () => {
    mostrar({
      [OBTENER]: () => Response.json({ ...EXPEDIENTE, estado: 'pendiente_pago', costo: '15.00', venceEn: undefined, pagoEnCurso: true }),
      [ESTADO_DEL_PAGO]: () =>
        Response.json({ estado: 'pendiente', expedienteEstado: 'pendiente_pago', intentos: [{ estado: 'pendiente', ocurridoEn: '2026-12-03T20:45:00Z' }] }),
    })

    const historial = await screen.findByRole('list', { name: 'Historial de pagos' })
    expect(within(historial).getByRole('listitem')).toHaveTextContent('Pago iniciado el 03/12/2026 a las 3:45 p. m. Aún no se confirma.')
  })

  it('un trámite gratuito o sin intentos no muestra el historial ni consulta los pagos', async () => {
    const api = mostrar()

    await screen.findByRole('heading', { level: 1, name: 'Expediente 2026-000001' })
    expect(screen.queryByRole('list', { name: 'Historial de pagos' })).not.toBeInTheDocument()
    expect(api.veces(ESTADO_DEL_PAGO)).toBe(0)
  })

  it('en revisión no ofrece pagar', async () => {
    mostrar()

    await screen.findByRole('heading', { level: 1, name: 'Expediente 2026-000001' })
    expect(screen.queryByRole('link', { name: 'Pagar ahora' })).not.toBeInTheDocument()
  })

  it('marca en el avance el paso actual', async () => {
    mostrar()

    const pasos = within(await screen.findByRole('list', { name: 'Avance del trámite' })).getAllByRole('listitem')
    expect(pasos).toHaveLength(4)
    expect(pasos[1]).toHaveAttribute('aria-current', 'step')
    for (const indice of [0, 2, 3]) {
      expect(pasos[indice]).not.toHaveAttribute('aria-current')
    }
  })

  it('dibuja el avance como línea de tiempo: una lista ordenada con el nombre y el estado de cada paso en texto (FR-286)', async () => {
    mostrar()

    const lista = await screen.findByRole('list', { name: 'Avance del trámite' })
    expect(lista.tagName).toBe('OL')
    const pasos = within(lista).getAllByRole('listitem')
    const nombres = ['Presentado', 'Revisión', 'Atención', 'Respuesta']
    const estados = ['Hecho', 'En curso', 'Pendiente', 'Pendiente']
    pasos.forEach((paso, indice) => {
      expect(within(paso).getByText(nombres[indice]!)).toBeInTheDocument()
      expect(within(paso).getByText(estados[indice]!)).toBeInTheDocument()
    })
  })

  it('cada paso lleva un marcador según su estado, oculto a lectores de pantalla porque el estado ya está en texto (FR-286)', async () => {
    mostrar()

    const pasos = within(await screen.findByRole('list', { name: 'Avance del trámite' })).getAllByRole('listitem')
    const marcadores = pasos.map((paso) => paso.querySelector('[data-marcador]'))
    expect(marcadores.map((m) => m?.getAttribute('data-marcador'))).toEqual(['hecho', 'actual', 'pendiente', 'pendiente'])
    for (const marcador of marcadores) {
      expect(marcador?.closest('[aria-hidden="true"]')).not.toBeNull()
    }
  })

  it('los pasos que no son el último llevan una línea que los une con el siguiente', async () => {
    mostrar()

    const pasos = within(await screen.findByRole('list', { name: 'Avance del trámite' })).getAllByRole('listitem')
    expect(pasos.map((paso) => paso.querySelector('[data-conector]') !== null)).toEqual([true, true, true, false])
  })

  it('con el plazo suspendido lo dice en lugar de la fecha', async () => {
    mostrar({ [OBTENER]: () => Response.json({ ...EXPEDIENTE, plazoSuspendido: true }) })

    expect(await screen.findByText(/El plazo está suspendido/)).toBeInTheDocument()
  })

  it('enlaza a sus constancias', async () => {
    mostrar()

    expect(await screen.findByRole('link', { name: 'Constancia de presentación' })).toHaveAttribute('href', '/constancias/c1')
  })

  // Observado (T284, pantalla 45 con observaciones, FR-215, FR-231, FR-233)

  const OBSERVADO = {
    ...EXPEDIENTE,
    estado: 'observado',
    nota: 'Su trámite tiene una observación. Corríjala para continuar.',
    plazoSuspendido: true,
    venceEn: undefined,
    observacion: {
      motivo: 'La carta poder no tiene firma.',
      requisitos: ['Carta poder simple', 'Declaración de no tener deudas'],
      subsanarHasta: '2026-12-03T16:20:00Z',
      vencida: false,
    },
  }

  it('observado muestra la observación con su motivo, los requisitos y hasta cuándo puede subsanar', async () => {
    mostrar({ [OBTENER]: () => Response.json(OBSERVADO) })

    const observacion = await screen.findByRole('region', { name: 'Observación' })
    expect(within(observacion).getByText('La carta poder no tiene firma.')).toBeInTheDocument()
    expect(within(within(observacion).getByRole('list', { name: 'Requisitos observados' })).getAllByRole('listitem').map((r) => r.textContent)).toEqual([
      'Carta poder simple',
      'Declaración de no tener deudas',
    ])
    expect(within(observacion).getByText('Tiene hasta el 03/12/2026 a las 11:20 a. m. para subsanar.')).toBeInTheDocument()
    expect(screen.getByText('Observado')).toBeInTheDocument()
    expect(screen.getByText(/El plazo está suspendido/)).toBeInTheDocument()
  })

  it('la observación notificada en la casilla dice cuándo surte efecto (T409, FR-294)', async () => {
    mostrar({ [OBTENER]: () => Response.json({ ...OBSERVADO, observacion: { ...OBSERVADO.observacion, surteEfectoEn: '2026-12-01T13:00:00Z' } }) })

    const observacion = await screen.findByRole('region', { name: 'Observación' })
    expect(
      within(observacion).getByText('El plazo para subsanar corre desde que la notificación surte efecto, el 01/12/2026 a las 8:00 a. m.'),
    ).toBeInTheDocument()
  })

  it('una observación anterior a la enmienda 20 no menciona cuándo surte efecto', async () => {
    mostrar({ [OBTENER]: () => Response.json(OBSERVADO) })

    const observacion = await screen.findByRole('region', { name: 'Observación' })
    expect(within(observacion).queryByText(/surte efecto/)).not.toBeInTheDocument()
  })

  it('observado ofrece «Subsanar la observación» hacia la pantalla 46', async () => {
    mostrar({ [OBTENER]: () => Response.json(OBSERVADO) })

    expect(await screen.findByRole('link', { name: 'Subsanar la observación' })).toHaveAttribute('href', '/expedientes/e1/subsanar')
  })

  it('con la subsanación vencida lo dice y ya no ofrece subsanar', async () => {
    mostrar({ [OBTENER]: () => Response.json({ ...OBSERVADO, observacion: { ...OBSERVADO.observacion, vencida: true } }) })

    const observacion = await screen.findByRole('region', { name: 'Observación' })
    expect(within(observacion).getByText('El plazo para subsanar venció el 03/12/2026 a las 11:20 a. m.')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Subsanar la observación' })).not.toBeInTheDocument()
  })

  it('en otro estado no muestra la sección de observación ni el enlace para subsanar', async () => {
    mostrar()

    await screen.findByRole('heading', { level: 1, name: 'Expediente 2026-000001' })
    expect(screen.queryByRole('region', { name: 'Observación' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Subsanar la observación' })).not.toBeInTheDocument()
  })

  it('un expediente ajeno o inexistente se informa sin detalles', async () => {
    mostrar({ [OBTENER]: () => problema(404, 'no_encontrado') })

    expect(await screen.findByRole('heading', { name: 'No encontramos este expediente' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ir a mi casilla' })).toHaveAttribute('href', '/casilla')
  })

  it('si falla la carga ofrece reintentar', async () => {
    mostrar({ [OBTENER]: () => problema(500, 'desconocido') })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Reintentar|Intentar de nuevo/ })).toBeInTheDocument()
  })
})
