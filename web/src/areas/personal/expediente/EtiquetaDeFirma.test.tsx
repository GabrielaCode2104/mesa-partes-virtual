import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { renderizar, simularApi } from '../../../pruebas/ayudas'
import { expedienteParaAprobacion, expedienteResuelto, FIRMA } from '../datosDePrueba'
import { PantallaDeExpedienteDeGestion } from './PantallaDeExpedienteDeGestion'
import { PantallaDeResolver } from './PantallaDeResolver'

const OBTENER = 'GET /gestion/expedientes/e1'
const RESOLVER = 'POST /gestion/expedientes/e1/resolver'

const TEXTO = 'Firmado electrónicamente por Jorge Palomino Ccori, Director, Dirección'

/** T500 (FR-326): la etiqueta de firma del director y la del visto bueno, que no se confunden. */
describe('Etiqueta de firma (T500)', () => {
  it('aparece en la pantalla del director tras firmar, con fecha, resultado, huella, código y leyenda', async () => {
    const usuario = userEvent.setup()
    const api = simularApi({
      [OBTENER]: () => Response.json(expedienteParaAprobacion()),
      [RESOLVER]: () => Response.json(expedienteResuelto()),
    })
    renderizar(<PantallaDeResolver cliente={api.cliente} expedienteId="e1" />, { ruta: '/institucion/expedientes/e1/resolver' })

    await usuario.click(await screen.findByRole('button', { name: 'Firmar y resolver' }))

    const etiqueta = within(await screen.findByRole('group', { name: 'Etiqueta de firma' }))
    expect(etiqueta.getByText(TEXTO)).toBeInTheDocument()
    expect(etiqueta.getByText(/04\/12\/2026 10:12 a\. m\./)).toBeInTheDocument()
    expect(etiqueta.getByText(/Aprobado/)).toBeInTheDocument()
    expect(etiqueta.getByText(`SHA-256 del original ${'c'.repeat(64)}`)).toBeInTheDocument()
    expect(etiqueta.getByText('Código de verificación K7M2-9QXA')).toBeInTheDocument()
    expect(etiqueta.getByText('Firma electrónica simple. No es firma digital con certificado acreditado')).toBeInTheDocument()
  })

  it('aparece en el evento «Firmado» de la hoja de ruta, con el mismo texto', async () => {
    const api = simularApi({ [OBTENER]: () => Response.json(expedienteResuelto()) })
    renderizar(<PantallaDeExpedienteDeGestion cliente={api.cliente} expedienteId="e1" subirRespuesta={vi.fn()} />, {
      ruta: '/institucion/expedientes/e1',
    })

    const hoja = within(await screen.findByRole('list', { name: 'Hoja de ruta' }))
    const firmado = hoja.getByText('Firmado').closest('li')!
    expect(within(firmado).getByText(TEXTO)).toBeInTheDocument()
    expect(within(firmado).getByText('Código de verificación K7M2-9QXA')).toBeInTheDocument()
  })

  it('el visto bueno se etiqueta distinto, sin «Firmado», huella ni código', async () => {
    const base = expedienteResuelto({ firma: { ...FIRMA, etiqueta: undefined } })
    const api = simularApi({
      [OBTENER]: () =>
        Response.json({
          ...base,
          estado: 'derivado',
          movimientos: [
            ...base.movimientos.slice(0, 1),
            {
              secuencia: 2,
              accion: 'visto_bueno_dado',
              creadoEn: '2026-12-02T15:00:00Z',
              actor: 'Rosa Pérez, Responsable de área',
              estadoNuevo: 'en_atencion',
              comentario: 'Visto bueno de Rosa Pérez, Responsable de área, Secretaría académica',
            },
          ],
          firma: undefined,
        }),
    })
    renderizar(<PantallaDeExpedienteDeGestion cliente={api.cliente} expedienteId="e1" subirRespuesta={vi.fn()} />, {
      ruta: '/institucion/expedientes/e1',
    })

    const hoja = within(await screen.findByRole('list', { name: 'Hoja de ruta' }))
    const visto = hoja.getByText('Visto bueno dado').closest('li')!
    expect(within(visto).getByText('Visto bueno de Rosa Pérez, Responsable de área, Secretaría académica')).toBeInTheDocument()
    expect(visto).not.toHaveTextContent('Firmado')
    expect(visto).not.toHaveTextContent('SHA-256')
    expect(visto).not.toHaveTextContent('Código de verificación')
  })
})
