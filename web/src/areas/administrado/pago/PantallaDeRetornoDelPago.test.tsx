import { focusManager } from '@tanstack/react-query'
import { act, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { renderizar, simularApi } from '../../../pruebas/ayudas'
import { ProveedorDeInstitucion } from '../../comun/ContextoDeInstitucion'
import { PantallaDeRetornoDelPago } from './PantallaDeRetornoDelPago'

const EXPEDIENTE = 'GET /expedientes/e1'
const ESTADO = 'GET /expedientes/e1/pagos/estado'
const BASE = { id: 'e1', numero: '2026-000123', tramite: 'Certificado de estudios', actualizadoEn: '2026-12-01T15:00:00Z' }
const PENDIENTE = { estado: 'pendiente', expedienteEstado: 'pendiente_pago', modo: 'prueba' }
const APROBADO = {
  estado: 'aprobado',
  expedienteEstado: 'en_revision',
  constanciaPagoId: 'cp1',
  modo: 'prueba',
  pagoAprobado: { monto: '15.00', aprobadoEn: '2026-12-03T20:27:00Z', medio: 'yape', numeroOperacion: '123456789' },
}

function mostrar(
  estados: unknown[],
  opciones: { limiteMs?: number; expediente?: object; avisosPorSms?: boolean; reconsulta?: () => Response } = {},
) {
  let vez = 0
  const api = simularApi({
    // «Actualizar estado» (T508): por defecto el servidor repite el estado guardado.
    'POST /expedientes/e1/pagos/reconsultar': opciones.reconsulta ?? (() => Response.json(estados[Math.min(vez, estados.length - 1)])),
    [EXPEDIENTE]: () => Response.json(opciones.expediente ?? { ...BASE, estado: 'pendiente_pago' }),
    [ESTADO]: () => Response.json(estados[Math.min(vez++, estados.length - 1)]),
    'GET /institucion/actual': () =>
      Response.json({
        nombre: 'Colegio Los Andes',
        tipo: 'privada',
        subdominio: 'losandes',
        colorInstitucional: '#1F3A5F',
        avisosPorSms: opciones.avisosPorSms ?? false,
        horario: [],
      }),
  })
  const pantalla = <PantallaDeRetornoDelPago cliente={api.cliente} expedienteId="e1" intervaloMs={20} limiteMs={opciones.limiteMs ?? 60_000} />
  renderizar(
    // Con `avisosPorSms` definido la pantalla se ve dentro del proveedor de la institución, como en la aplicación.
    opciones.avisosPorSms === undefined ? pantalla : <ProveedorDeInstitucion cliente={api.cliente}>{pantalla}</ProveedorDeInstitucion>,
    // Lo que agrega Mercado Pago a la dirección de retorno no debe influir en nada.
    { ruta: '/pago/retorno?expediente=e1&status=approved&collection_status=approved&payment_id=123' },
  )
  return api
}

afterEach(() => {
  vi.useRealTimers()
  focusManager.setFocused(undefined)
})

/** 3 de diciembre de 2026, 3:27 p. m. en Lima. */
const A_LAS_3_27 = new Date('2026-12-03T20:27:00Z')

/** Pantalla con los valores reales (consulta cada 3 s y límite de 60 s) y un botón que la vuelve a abrir con la misma caché. */
function mostrarConRelojSimulado(estado: () => Response | Promise<Response>, reconsulta: () => Response | Promise<Response> = () => Response.json(PENDIENTE)) {
  const api = simularApi({
    [EXPEDIENTE]: () => Response.json({ ...BASE, estado: 'pendiente_pago' }),
    [ESTADO]: estado,
    'POST /expedientes/e1/pagos/reconsultar': reconsulta,
  })
  function DosVisitas() {
    const [visita, setVisita] = useState(1)
    return (
      <>
        <button type="button" onClick={() => setVisita((v) => v + 1)}>
          Volver a abrir
        </button>
        <PantallaDeRetornoDelPago key={visita} cliente={api.cliente} expedienteId="e1" />
      </>
    )
  }
  renderizar(<DosVisitas />, { ruta: '/pago/retorno?expediente=e1' })
  return api
}

/** T367 (enmienda 9, FR-281): el retorno deja de esperar a los 60 segundos medidos con el reloj desde que se abre. */
describe('PantallaDeRetornoDelPago: tiempo máximo por reloj (T367)', () => {
  it('a los 60 segundos pasa a «Su pago aún no se confirma» aunque las consultas se detengan', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    let vez = 0
    // La primera consulta responde «pendiente»; las siguientes no responden nunca.
    mostrarConRelojSimulado(() => (vez++ === 0 ? Response.json(PENDIENTE) : new Promise<Response>(() => {})))

    expect(await screen.findByRole('heading', { level: 1, name: 'Estamos confirmando su pago' })).toBeInTheDocument()
    await vi.advanceTimersByTimeAsync(59_000)
    expect(screen.getByRole('heading', { level: 1, name: 'Estamos confirmando su pago' })).toBeInTheDocument()

    await vi.advanceTimersByTimeAsync(1_000)
    expect(await screen.findByRole('heading', { level: 1, name: 'Su pago aún no se confirma' })).toBeInTheDocument()
  })

  it('cuenta también con la pestaña en segundo plano: al volver ya pasó el tiempo, sin recargar', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    mostrarConRelojSimulado(() => Response.json(PENDIENTE))
    await screen.findByRole('heading', { level: 1, name: 'Estamos confirmando su pago' })

    // En segundo plano el navegador demora los temporizadores: solo avanza el reloj y la pestaña vuelve al frente.
    vi.setSystemTime(Date.now() + 61_000)
    act(() => document.dispatchEvent(new Event('visibilitychange')))

    expect(await screen.findByRole('heading', { level: 1, name: 'Su pago aún no se confirma' })).toBeInTheDocument()
  })

  it('mientras espera consulta cada 3 segundos también con la pestaña en segundo plano', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const api = mostrarConRelojSimulado(() => Response.json(PENDIENTE))
    await screen.findByRole('heading', { level: 1, name: 'Estamos confirmando su pago' })
    focusManager.setFocused(false)
    const antes = api.veces(ESTADO)

    await vi.advanceTimersByTimeAsync(9_000)

    expect(api.veces(ESTADO)).toBeGreaterThanOrEqual(antes + 3)
  })

  it('una segunda visita empieza su propia cuenta', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const usuario = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    mostrarConRelojSimulado(() => Response.json(PENDIENTE))
    await screen.findByRole('heading', { level: 1, name: 'Estamos confirmando su pago' })
    await vi.advanceTimersByTimeAsync(60_000)
    await screen.findByRole('heading', { level: 1, name: 'Su pago aún no se confirma' })

    await usuario.click(screen.getByRole('button', { name: 'Volver a abrir' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Estamos confirmando su pago' })).toBeInTheDocument()
    await vi.advanceTimersByTimeAsync(30_000)
    expect(screen.getByRole('heading', { level: 1, name: 'Estamos confirmando su pago' })).toBeInTheDocument()
  })

  it('«Actualizar estado» muestra «Consultando…», luego la hora de la última consulta y queda deshabilitado 5 segundos', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    vi.setSystemTime(A_LAS_3_27)
    const usuario = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    let responder: (() => void) | undefined
    // La reconsulta del clic espera a que la prueba la deje responder.
    mostrarConRelojSimulado(
      () => Response.json(PENDIENTE),
      () => new Promise<Response>((resolver) => (responder = () => resolver(Response.json(PENDIENTE)))),
    )
    await screen.findByRole('heading', { level: 1, name: 'Estamos confirmando su pago' })

    await usuario.click(screen.getByRole('button', { name: 'Actualizar estado' }))
    const consultando = await screen.findByRole('button', { name: 'Consultando…' })
    expect(consultando).toBeDisabled()

    await act(async () => responder?.())
    const actualizar = await screen.findByRole('button', { name: 'Actualizar estado' })
    expect(screen.getByText('Última consulta a las 3:27 p. m.')).toBeInTheDocument()
    expect(actualizar).toBeDisabled()

    await act(() => vi.advanceTimersByTimeAsync(4_000))
    expect(screen.getByRole('button', { name: 'Actualizar estado' })).toBeDisabled()
    await act(() => vi.advanceTimersByTimeAsync(1_000))
    expect(screen.getByRole('button', { name: 'Actualizar estado' })).toBeEnabled()
  })
})

/** Pantallas 42 (confirmando) y 43 (resultado) (T266, FR-219, FR-220, FR-259): el retorno solo consulta el estado guardado. */
describe('PantallaDeRetornoDelPago (pantallas 42 y 43)', () => {
  it('aunque Mercado Pago diga «approved» en la dirección, muestra «confirmando» mientras el servidor no lo confirme', async () => {
    const api = mostrar([PENDIENTE])

    expect(await screen.findByRole('heading', { level: 1, name: 'Estamos confirmando su pago' })).toBeInTheDocument()
    expect(screen.getByText(/Volver de Mercado Pago no basta para confirmar el pago/)).toBeInTheDocument()
    expect(screen.queryByText('Recibimos su pago')).not.toBeInTheDocument()
    // Solo lecturas, y sin reenviar lo que trajo el navegador.
    expect(api.veces(ESTADO)).toBeGreaterThanOrEqual(1)
    expect(api.total()).toBe(api.veces(ESTADO) + api.veces(EXPEDIENTE))
    expect(api.solicitudDe(ESTADO).url).not.toMatch(/status|payment_id|approved/)
  })

  it('pasa a «pagado» cuando el servidor lo confirma, con la constancia de pago y el expediente en revisión (pantalla 43)', async () => {
    mostrar([PENDIENTE, APROBADO], { expediente: { ...BASE, estado: 'en_revision', venceEn: '2026-12-09T22:00:00Z' } })

    expect(await screen.findByRole('heading', { level: 1, name: 'Recibimos su pago' })).toBeInTheDocument()
    expect(screen.getByText('Pagado')).toBeInTheDocument()
    expect(screen.getByText('2026-000123')).toBeInTheDocument()
    expect(screen.getByText(/Su expediente pasó a revisión en mesa de partes/)).toBeInTheDocument()
    expect(screen.getByText(/vence el 09\/12\/2026/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ver la constancia de pago' })).toHaveAttribute('href', '/constancias/cp1')
    expect(screen.getByRole('link', { name: 'Ver mi expediente' })).toHaveAttribute('href', '/expedientes/e1')
    expect(document.body).not.toHaveTextContent(/comprobante/i)
  })

  it('la pantalla 43 muestra el monto, la fecha y hora, el medio en lenguaje simple y el número de operación (FR-283)', async () => {
    mostrar([APROBADO], { expediente: { ...BASE, estado: 'en_revision' } })

    await screen.findByRole('heading', { level: 1, name: 'Recibimos su pago' })
    expect(screen.getByText('S/ 15.00')).toBeInTheDocument()
    expect(screen.getByText('03/12/2026, 3:27 p. m.')).toBeInTheDocument()
    expect(screen.getByText('Yape')).toBeInTheDocument()
    expect(screen.getByText('123456789')).toBeInTheDocument()
  })

  /** Pares etiqueta y valor de la lista del resultado. */
  function filasDelPago(): [string, string][] {
    const tarjeta = screen.getByRole('heading', { level: 1, name: 'Recibimos su pago' }).closest('section')!
    return [...tarjeta.querySelectorAll('dt')].map((etiqueta) => [etiqueta.textContent ?? '', etiqueta.nextElementSibling?.textContent ?? ''])
  }

  it('T417: es una tarjeta de 45 rem con la lista del pago y el número de expediente y el de operación sin partirse (RNF-31)', async () => {
    mostrar([APROBADO], { expediente: { ...BASE, estado: 'en_revision' } })

    await screen.findByRole('heading', { level: 1, name: 'Recibimos su pago' })
    expect(document.querySelector('[data-ancho="asistente"]')).toHaveClass('lg:max-w-[45rem]')
    expect(filasDelPago()).toEqual([
      ['Expediente', '2026-000123'],
      ['Monto', 'S/ 15.00'],
      ['Fecha y hora', '03/12/2026, 3:27 p. m.'],
      ['Medio de pago', 'Yape'],
      ['N.º de operación de Mercado Pago', '123456789'],
    ])
    expect(screen.getByText('2026-000123')).toHaveClass('whitespace-nowrap')
    expect(screen.getByText('123456789')).toHaveClass('whitespace-nowrap')
    expect(screen.getByText('Pagado')).toHaveClass('whitespace-nowrap')
  })

  it('T417: dice que la constancia no reemplaza la boleta y que el plazo vence con su hora', async () => {
    mostrar([APROBADO], { expediente: { ...BASE, estado: 'en_revision', venceEn: '2026-12-09T22:00:00Z' } })

    await screen.findByRole('heading', { level: 1, name: 'Recibimos su pago' })
    expect(screen.getByText('Esta constancia no reemplaza la boleta o el recibo de la institución.')).toBeInTheDocument()
    expect(screen.getByText(/vence el 09\/12\/2026 a las 5:00 p\. m\./)).toBeInTheDocument()
    // T505: un solo punto tras «p. m.».
    expect(document.body.textContent).not.toMatch(/[ap]\. m\.\./)
  })

  it('T417: «Ver la constancia de pago» es la única acción principal y «Ver mi expediente» es un enlace (RNF-31, regla 8)', async () => {
    mostrar([APROBADO], { expediente: { ...BASE, estado: 'en_revision' } })

    await screen.findByRole('heading', { level: 1, name: 'Recibimos su pago' })
    const principal = screen.getByRole('link', { name: 'Ver la constancia de pago' })
    expect(principal.className).toContain('bg-lacre')
    expect(principal).toHaveClass('lg:w-auto')
    const enlace = screen.getByRole('link', { name: 'Ver mi expediente' })
    expect(enlace.className).not.toContain('bg-lacre')
    expect(enlace.className).not.toContain('border-tinta-sepia')
  })

  it('«Actualizar estado» pide al servidor que consulte de nuevo (T508)', async () => {
    const usuario = userEvent.setup()
    const api = mostrar([PENDIENTE], { limiteMs: 30 })

    await screen.findByRole('heading', { level: 1, name: 'Su pago aún no se confirma' })
    await usuario.click(screen.getByRole('button', { name: 'Actualizar estado' }))

    await screen.findByText(/Última consulta a las/)
    expect(api.veces('POST /expedientes/e1/pagos/reconsultar')).toBe(1)
  })

  describe('«Actualizar estado» consulta a Mercado Pago por el servidor (T508, FR-321)', () => {
    const RECONSULTAR = 'POST /expedientes/e1/pagos/reconsultar'

    it('pide la reconsulta al servidor y muestra el resultado que devuelve, sin mirar la dirección de retorno', async () => {
      const usuario = userEvent.setup()
      const api = mostrar([PENDIENTE], { limiteMs: 30, reconsulta: () => Response.json(APROBADO) })

      await screen.findByRole('heading', { level: 1, name: 'Su pago aún no se confirma' })
      await usuario.click(screen.getByRole('button', { name: 'Actualizar estado' }))

      expect(await screen.findByRole('heading', { level: 1, name: 'Recibimos su pago' })).toBeInTheDocument()
      expect(api.veces(RECONSULTAR)).toBe(1)
    })

    it('si Mercado Pago no responde avisa que no cambió nada, mantiene la pantalla y deja volver a intentar', async () => {
      const usuario = userEvent.setup()
      mostrar([PENDIENTE], {
        limiteMs: 30,
        reconsulta: () =>
          Response.json({ codigo: 'pago_no_disponible', titulo: 'No disponible', detalle: 'x', estado: 503 }, { status: 503, headers: { 'Content-Type': 'application/problem+json' } }),
      })

      await screen.findByRole('heading', { level: 1, name: 'Su pago aún no se confirma' })
      await usuario.click(screen.getByRole('button', { name: 'Actualizar estado' }))

      expect(await screen.findByText(/No pudimos consultar el estado del pago en Mercado Pago\. No se cambió nada\./)).toBeInTheDocument()
      expect(screen.getByRole('heading', { level: 1, name: 'Su pago aún no se confirma' })).toBeInTheDocument()
    })

    it('ofrece «Volver a intentar el pago», que lleva a la pantalla de pago del mismo expediente sin crear otro', async () => {
      mostrar([PENDIENTE], { limiteMs: 30 })

      await screen.findByRole('heading', { level: 1, name: 'Su pago aún no se confirma' })

      const volver = screen.getByRole('link', { name: 'Volver a intentar el pago' })
      expect(volver).toHaveAttribute('href', '/expedientes/e1/pagar')
      expect(volver.className).not.toContain('bg-lacre')
    })
  })

  it('si tarda, pide no pagar otra vez y ofrece ir al expediente', async () => {
    mostrar([PENDIENTE], { limiteMs: 30 })

    expect(await screen.findByRole('heading', { level: 1, name: 'Su pago aún no se confirma' })).toBeInTheDocument()
    expect(screen.getByText(/No pague otra vez/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ir a mi expediente' })).toHaveAttribute('href', '/expedientes/e1')
  })

  it('un pago rechazado muestra el motivo en lenguaje simple y permite reintentar sin crear otro expediente', async () => {
    mostrar([{ estado: 'rechazado', expedienteEstado: 'pendiente_pago', motivoRechazo: 'Su banco no autorizó el pago.' }])

    expect(await screen.findByRole('heading', { level: 1, name: 'El pago no se completó' })).toBeInTheDocument()
    const alerta = screen.getByRole('alert')
    expect(alerta).toHaveTextContent('Su banco no autorizó el pago.')
    expect(alerta).toHaveTextContent('No se le cobró nada')
    expect(screen.getByText(/sigue pendiente de pago/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Intentar pagar de nuevo' })).toHaveAttribute('href', '/expedientes/e1/pagar')
  })

  it('el recuadro del motivo de rechazo recibe el foco con un solo borde discreto del color del recuadro, sin contorno doble (observación 19)', async () => {
    mostrar([{ estado: 'rechazado', expedienteEstado: 'pendiente_pago', motivoRechazo: 'Su banco no autorizó el pago.' }])

    const alerta = await screen.findByRole('alert')

    expect(alerta).toHaveFocus()
    expect(alerta.className).toContain('focus-visible:outline-lacre')
    expect(alerta.className).toContain('focus-visible:outline-offset-0')
    expect(alerta.className).not.toContain('outline-offset-2')
    expect(alerta.className).not.toContain('outline-tinta-sepia')
  })

  describe('avisos por SMS (T379, FR-287)', () => {
    const ARCHIVADO = [{ ...APROBADO, expedienteEstado: 'archivado', pagoRecibidoConExpedienteArchivado: true }]
    const ARCHIVADO_EXPEDIENTE = { expediente: { ...BASE, estado: 'archivado' } }

    it('con los avisos por SMS activos el pago con expediente archivado dice que avisará por correo y SMS', async () => {
      mostrar(ARCHIVADO, { ...ARCHIVADO_EXPEDIENTE, avisosPorSms: true })

      expect(await screen.findByText(/Le avisaremos por\s+correo y SMS\./)).toBeInTheDocument()
    })

    it('sin los avisos por SMS el pago con expediente archivado dice solo por correo y no menciona el SMS', async () => {
      mostrar(ARCHIVADO, { ...ARCHIVADO_EXPEDIENTE, avisosPorSms: false })

      expect(await screen.findByText(/Le avisaremos por\s+correo\./)).toBeInTheDocument()
      expect(screen.queryByText(/SMS/)).not.toBeInTheDocument()
    })

    it('«Su pago aún no se confirma» menciona el SMS solo si está activo', async () => {
      mostrar([PENDIENTE], { limiteMs: 0, avisosPorSms: false })

      await screen.findByRole('heading', { level: 1, name: 'Su pago aún no se confirma' })
      expect(screen.getByText(/se lo avisaremos por correo\./)).toBeInTheDocument()
      expect(screen.queryByText(/SMS/)).not.toBeInTheDocument()
    })

    it('«Su pago aún no se confirma» con los avisos por SMS activos dice por correo y SMS', async () => {
      mostrar([PENDIENTE], { limiteMs: 0, avisosPorSms: true })

      await screen.findByRole('heading', { level: 1, name: 'Su pago aún no se confirma' })
      await screen.findByText(/se lo avisaremos por correo y SMS\./)
    })
  })

  it('un pago que llegó con el expediente archivado lo dice y pide no pagar otra vez', async () => {
    mostrar([{ ...APROBADO, expedienteEstado: 'archivado', pagoRecibidoConExpedienteArchivado: true }], {
      expediente: { ...BASE, estado: 'archivado' },
    })

    expect(await screen.findByRole('heading', { level: 1, name: 'Recibimos su pago, pero el expediente ya estaba archivado' })).toBeInTheDocument()
    expect(screen.getByText(/la institución evaluará la devolución/)).toBeInTheDocument()
    expect(screen.getByText(/No pague otra vez/)).toBeInTheDocument()
  })
})
