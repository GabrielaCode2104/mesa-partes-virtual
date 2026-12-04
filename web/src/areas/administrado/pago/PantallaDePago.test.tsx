import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { columnaDe, problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { archivosDeProduccion } from '../../../pruebas/detectorDePuntuacion'
import { PantallaDePago } from './PantallaDePago'

const EXPEDIENTE = 'GET /expedientes/e1'
const ESTADO = 'GET /expedientes/e1/pagos/estado'
const INICIAR = 'POST /expedientes/e1/pagos'
const PENDIENTE = {
  id: 'e1',
  numero: '2026-000123',
  tramite: 'Certificado de estudios',
  estado: 'pendiente_pago',
  actualizadoEn: '2026-12-01T15:00:00Z',
  costo: '30.00',
  debePagar: true,
}
const SIN_PAGO = { estado: 'sin_pago', expedienteEstado: 'pendiente_pago', modo: 'prueba' }
const INICIADO = { pagoId: 'p1', urlDePago: 'https://www.mercadopago.com.pe/checkout/o1', modo: 'prueba', monto: '30.00' }
const PAGAR = 'Pagar S/ 30.00 con Mercado Pago'

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const irA = vi.fn<(url: string) => void>()
  const api = simularApi({
    [EXPEDIENTE]: () => Response.json(PENDIENTE),
    [ESTADO]: () => Response.json(SIN_PAGO),
    [INICIAR]: () => Response.json(INICIADO, { status: 201 }),
    ...respuestas,
  })
  renderizar(<PantallaDePago cliente={api.cliente} expedienteId="e1" irA={irA} />, { ruta: '/expedientes/e1/pagar' })
  return { api, irA }
}

/** Pantallas 41 y 42 (T266, FR-216, FR-217, FR-259, RNF-16): resumen antes de pagar y redirección a Mercado Pago. */
describe('PantallaDePago (pantallas 41 y 42)', () => {
  it('resume el expediente, ofrece tarjeta o Yape y avisa antes del botón que el pago no se devuelve automáticamente', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { level: 1, name: 'Pagar su trámite' })).toBeInTheDocument()
    expect(screen.getByText('2026-000123')).toBeInTheDocument()
    expect(screen.getByText('Certificado de estudios')).toBeInTheDocument()
    expect(screen.getByText(/Puede pagar con tarjeta o Yape/)).toBeInTheDocument()
    expect(screen.getByText(/nunca recibe ni guarda los datos de su tarjeta/)).toBeInTheDocument()
    const aviso = screen.getByText(/no se devuelve automáticamente/)
    const boton = screen.getByRole('button', { name: PAGAR })
    expect(aviso.compareDocumentPosition(boton) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    expect(screen.getByText(/Este monto lo fija la institución/)).toBeInTheDocument()
  })

  it('al entrar directo, sin estado de navegación, muestra el monto del expediente en grande junto al número y el trámite (FR-282)', async () => {
    mostrar()

    const monto = await screen.findByText('S/ 30.00')
    expect(monto).toHaveClass('text-3xl')
    const resumen = monto.closest('section')
    expect(resumen).not.toBeNull()
    expect(resumen).toHaveTextContent('2026-000123')
    expect(resumen).toHaveTextContent('Certificado de estudios')
    expect(screen.getByText('Monto a pagar')).toBeInTheDocument()
  })

  it('muestra el aviso de entorno de prueba solo si el modo no es de producción', async () => {
    mostrar()
    expect(await screen.findByText('Entorno de prueba')).toBeInTheDocument()
  })

  it('en producción no muestra el aviso de entorno de prueba', async () => {
    mostrar({ [ESTADO]: () => Response.json({ ...SIN_PAGO, modo: 'produccion' }) })

    await screen.findByRole('button', { name: PAGAR })
    expect(screen.queryByText('Entorno de prueba')).not.toBeInTheDocument()
  })

  it('al pagar inicia el pago sin monto ni trámite en la solicitud y lleva a la página de Mercado Pago (pantalla 42)', async () => {
    const usuario = userEvent.setup()
    const { api, irA } = mostrar()

    await usuario.click(await screen.findByRole('button', { name: PAGAR }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Lo llevamos a Mercado Pago' })).toBeInTheDocument()
    expect(screen.getByText(/Pagará S\/ 30.00 en la página segura de Mercado Pago/)).toBeInTheDocument()
    await waitFor(() => expect(irA).toHaveBeenCalledWith(INICIADO.urlDePago))
    expect(api.veces(INICIAR)).toBe(1)
    const cuerpo = await api.solicitudDe(INICIAR).text()
    expect(cuerpo).not.toMatch(/monto|moneda|tramite|amount/i)
  })

  it('en el escritorio el resumen del pago va a la izquierda y las advertencias con el botón de pagar a la derecha (T382, RNF-30)', async () => {
    mostrar()
    await screen.findByRole('button', { name: PAGAR })

    const izquierda = within(columnaDe('izquierda'))
    expect(izquierda.getByText('2026-000123')).toBeInTheDocument()
    expect(izquierda.getByText('S/ 30.00')).toBeInTheDocument()
    expect(izquierda.queryByRole('button', { name: PAGAR })).not.toBeInTheDocument()

    const derecha = within(columnaDe('derecha'))
    expect(derecha.getByText('Antes de pagar')).toBeInTheDocument()
    expect(derecha.getByRole('button', { name: PAGAR })).toBeInTheDocument()
  })

  it('por defecto la página de pago se abre en la misma pestaña con location.assign y nunca con window.open (FR-289)', async () => {
    const usuario = userEvent.setup()
    const asignar = vi.fn<(url: string) => void>()
    const abrir = vi.spyOn(window, 'open').mockImplementation(() => null)
    vi.stubGlobal('location', { ...window.location, assign: asignar })
    try {
      const api = simularApi({
        [EXPEDIENTE]: () => Response.json(PENDIENTE),
        [ESTADO]: () => Response.json(SIN_PAGO),
        [INICIAR]: () => Response.json(INICIADO, { status: 201 }),
      })
      renderizar(<PantallaDePago cliente={api.cliente} expedienteId="e1" />, { ruta: '/expedientes/e1/pagar' })

      await usuario.click(await screen.findByRole('button', { name: PAGAR }))

      await waitFor(() => expect(asignar).toHaveBeenCalledExactlyOnceWith(INICIADO.urlDePago))
      expect(abrir).not.toHaveBeenCalled()
    } finally {
      vi.unstubAllGlobals()
      abrir.mockRestore()
    }
  })

  it('ningún código de la aplicación abre ventanas nuevas con window.open (FR-289)', () => {
    const fuentes = archivosDeProduccion(resolve(process.cwd(), 'src')).filter((ruta) => /window\.open\s*\(|target=["']_blank["']/.test(readFileSync(ruta, 'utf8')))

    expect(fuentes).toEqual([])
  })

  it('si la institución no habilitó el pago en línea lo dice y deshabilita el botón', async () => {
    const usuario = userEvent.setup()
    mostrar({ [INICIAR]: () => problema(422, 'pagos_no_habilitados') })

    await usuario.click(await screen.findByRole('button', { name: PAGAR }))

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('No se puede pagar en línea por ahora')
    expect(alerta).toHaveTextContent('Su expediente sigue registrado')
    expect(screen.getByRole('button', { name: PAGAR })).toBeDisabled()
  })

  it('si Mercado Pago no responde avisa que no se cobró nada y permite reintentar', async () => {
    const usuario = userEvent.setup()
    let veces = 0
    const { api, irA } = mostrar({
      [INICIAR]: () => (++veces === 1 ? problema(503, 'pasarela_no_disponible') : Response.json(INICIADO, { status: 201 })),
    })

    await usuario.click(await screen.findByRole('button', { name: PAGAR }))
    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('No se pudo iniciar el pago')
    expect(alerta).toHaveTextContent('No se le cobró nada')
    expect(alerta).toHaveFocus()

    await usuario.click(screen.getByRole('button', { name: PAGAR }))
    await waitFor(() => expect(irA).toHaveBeenCalledOnce())
    expect(api.veces(INICIAR)).toBe(2)
  })

  it('si el expediente ya no está pendiente de pago no ofrece pagar y lleva al expediente', async () => {
    mostrar({ [EXPEDIENTE]: () => Response.json({ ...PENDIENTE, estado: 'en_revision' }) })

    expect(await screen.findByText(/no tiene un pago pendiente/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Pagar/ })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ver mi expediente' })).toHaveAttribute('href', '/expedientes/e1')
  })

  it('un expediente ajeno o inexistente (404) no se puede pagar', async () => {
    mostrar({ [EXPEDIENTE]: () => problema(404, 'no_encontrado') })

    expect(await screen.findByText(/No encontramos este expediente/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Pagar/ })).not.toBeInTheDocument()
  })
})
