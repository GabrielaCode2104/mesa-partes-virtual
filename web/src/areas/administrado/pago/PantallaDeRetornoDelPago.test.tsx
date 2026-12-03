import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeRetornoDelPago } from './PantallaDeRetornoDelPago'

const EXPEDIENTE = 'GET /expedientes/e1'
const ESTADO = 'GET /expedientes/e1/pagos/estado'
const BASE = { id: 'e1', numero: '2026-000123', tramite: 'Certificado de estudios', actualizadoEn: '2026-12-01T15:00:00Z' }
const PENDIENTE = { estado: 'pendiente', expedienteEstado: 'pendiente_pago', modo: 'prueba' }
const APROBADO = { estado: 'aprobado', expedienteEstado: 'en_revision', constanciaPagoId: 'cp1', modo: 'prueba' }

function mostrar(estados: unknown[], opciones: { intentosMaximos?: number; expediente?: object } = {}) {
  let vez = 0
  const api = simularApi({
    [EXPEDIENTE]: () => Response.json(opciones.expediente ?? { ...BASE, estado: 'pendiente_pago' }),
    [ESTADO]: () => Response.json(estados[Math.min(vez++, estados.length - 1)]),
  })
  renderizar(
    <PantallaDeRetornoDelPago cliente={api.cliente} expedienteId="e1" intervaloMs={20} intentosMaximos={opciones.intentosMaximos ?? 100} />,
    // Lo que agrega Mercado Pago a la dirección de retorno no debe influir en nada.
    { ruta: '/pago/retorno?expediente=e1&status=approved&collection_status=approved&payment_id=123' },
  )
  return api
}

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

  it('pasa a «pagado» cuando el servidor lo confirma, con el comprobante y el expediente en revisión (pantalla 43)', async () => {
    mostrar([PENDIENTE, APROBADO], { expediente: { ...BASE, estado: 'en_revision', venceEn: '2026-12-09T22:00:00Z' } })

    expect(await screen.findByRole('heading', { level: 1, name: 'Recibimos su pago' })).toBeInTheDocument()
    expect(screen.getByText('Pagado')).toBeInTheDocument()
    expect(screen.getByText('2026-000123')).toBeInTheDocument()
    expect(screen.getByText(/Su expediente pasó a revisión en mesa de partes/)).toBeInTheDocument()
    expect(screen.getByText(/9 de diciembre de 2026/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ver el comprobante de pago' })).toHaveAttribute('href', '/constancias/cp1')
    expect(screen.getByRole('link', { name: 'Ver mi expediente' })).toHaveAttribute('href', '/expedientes/e1')
  })

  it('«Actualizar estado» vuelve a consultar el servidor', async () => {
    const usuario = userEvent.setup()
    const api = mostrar([PENDIENTE], { intentosMaximos: 1 })

    await screen.findByRole('heading', { level: 1, name: 'Su pago aún no se confirma' })
    const antes = api.veces(ESTADO)
    await usuario.click(screen.getByRole('button', { name: 'Actualizar estado' }))

    await screen.findByRole('heading', { level: 1, name: /Su pago aún no se confirma|Estamos confirmando su pago/ })
    expect(api.veces(ESTADO)).toBeGreaterThan(antes)
  })

  it('si tarda, pide no pagar otra vez y ofrece ir al expediente', async () => {
    mostrar([PENDIENTE], { intentosMaximos: 2 })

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

  it('un pago que llegó con el expediente archivado lo dice y pide no pagar otra vez', async () => {
    mostrar([{ ...APROBADO, expedienteEstado: 'archivado', pagoRecibidoConExpedienteArchivado: true }], {
      expediente: { ...BASE, estado: 'archivado' },
    })

    expect(await screen.findByRole('heading', { level: 1, name: 'Recibimos su pago, pero el expediente ya estaba archivado' })).toBeInTheDocument()
    expect(screen.getByText(/la institución evaluará la devolución/)).toBeInTheDocument()
    expect(screen.getByText(/No pague otra vez/)).toBeInTheDocument()
  })
})
