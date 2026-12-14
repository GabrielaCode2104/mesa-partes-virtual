import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { renderizar, simularApi } from '../../../pruebas/ayudas'
import { AREA_DIRECCION, AREA_TESORERIA, AREAS, expedienteDerivado, rutaDeGestion } from '../datosDePrueba'
import { PantallaDeExpedienteDeGestion } from './PantallaDeExpedienteDeGestion'

const OBTENER = 'GET /gestion/expedientes/e1'
const VISTO_BUENO = 'POST /gestion/expedientes/e1/dar-visto-bueno-y-derivar'

/** El expediente en atención en el área del visto bueno (Secretaría), con el siguiente paso en Dirección. */
const EN_VISTO_BUENO = (cambios: Record<string, unknown> = {}) =>
  expedienteDerivado({ estado: 'en_atencion', version: 3, accionesPermitidas: ['devolver', 'derivar', 'enviar_a_aprobacion'], ...cambios })

function mostrar(expediente: () => object, respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [OBTENER]: () => Response.json(expediente()),
    'GET /gestion/areas': () => Response.json(AREAS),
    ...respuestas,
  })
  renderizar(<PantallaDeExpedienteDeGestion cliente={api.cliente} expedienteId="e1" subirRespuesta={vi.fn()} />, {
    ruta: '/institucion/expedientes/e1',
  })
  return api
}

/** T499 (FR-313, FR-314, FR-312, FR-325): visto bueno, devolución y aprobación en la pantalla del expediente. */
describe('Visto bueno y derivación (T499)', () => {
  it('en un paso de visto bueno el botón primario es «Dar visto bueno y derivar» y el selector propone el siguiente paso', async () => {
    mostrar(() => EN_VISTO_BUENO())

    const boton = await screen.findByRole('button', { name: 'Dar visto bueno y derivar' })
    expect(boton).toHaveClass('bg-lacre') // el único botón principal
    const selector = await screen.findByLabelText('Derivar a')
    expect(selector).toHaveValue(AREA_DIRECCION)
    expect(screen.queryByLabelText('Motivo del desvío')).not.toBeInTheDocument()
  })

  it('en el paso de visto bueno no aparece «Enviar a aprobación»', async () => {
    mostrar(() => EN_VISTO_BUENO())

    await screen.findByRole('button', { name: 'Dar visto bueno y derivar' })
    expect(screen.queryByRole('button', { name: 'Enviar a aprobación' })).not.toBeInTheDocument()
  })

  it('«Enviar a aprobación» solo aparece en el paso aprobar y firmar y no hay visto bueno ahí', async () => {
    mostrar(() => EN_VISTO_BUENO({ ruta: rutaDeGestion(2) }))

    expect(await screen.findByRole('button', { name: 'Enviar a aprobación' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Dar visto bueno y derivar' })).not.toBeInTheDocument()
  })

  it('dar el visto bueno al siguiente paso envía la versión, sin destino ni motivo, y avisa del resultado', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(() => EN_VISTO_BUENO(), {
      [VISTO_BUENO]: () => Response.json(expedienteDerivado({ estado: 'derivado', version: 4, ruta: rutaDeGestion(2), accionesPermitidas: [] })),
    })

    await usuario.click(await screen.findByRole('button', { name: 'Dar visto bueno y derivar' }))

    expect(await api.cuerpoDe(VISTO_BUENO)).toEqual({ versionEsperada: 3 })
    expect(await screen.findByRole('status')).toHaveTextContent('Dio el visto bueno al expediente 2026-000007 y lo derivó a Dirección.')
  })

  it('elegir otro destino pide el motivo del desvío y no envía sin él', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(() => EN_VISTO_BUENO(), {
      [VISTO_BUENO]: () => Response.json(expedienteDerivado({ estado: 'derivado', version: 4, accionesPermitidas: [] })),
    })

    await usuario.selectOptions(await screen.findByLabelText('Derivar a'), AREA_TESORERIA)
    await usuario.click(screen.getByRole('button', { name: 'Dar visto bueno y derivar' }))

    expect(await screen.findByText('Escriba el motivo del desvío con al menos 3 letras.')).toBeInTheDocument()
    expect(api.veces(VISTO_BUENO)).toBe(0)

    await usuario.type(screen.getByLabelText('Motivo del desvío'), 'Falta el informe de Tesorería.')
    await usuario.click(screen.getByRole('button', { name: 'Dar visto bueno y derivar' }))

    expect(await api.cuerpoDe(VISTO_BUENO)).toEqual({
      versionEsperada: 3,
      areaDestinoId: AREA_TESORERIA,
      motivo: 'Falta el informe de Tesorería.',
    })
  })

  it('«Devolver al área anterior» es el botón de devolución, distinto del principal, y exige el motivo', async () => {
    const usuario = userEvent.setup()
    mostrar(() => EN_VISTO_BUENO())

    const devolver = await screen.findByRole('button', { name: 'Devolver al área anterior' })
    expect(devolver).toHaveClass('boton-devolucion')
    await usuario.click(devolver)
    const dialogo = within(screen.getByRole('dialog'))
    await usuario.click(dialogo.getByRole('button', { name: 'Devolver' }))

    expect(await dialogo.findByText('Escriba el motivo con al menos 3 letras.')).toBeInTheDocument()
  })
})
