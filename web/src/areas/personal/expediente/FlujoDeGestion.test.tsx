import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { createMemoryRouter, RouterProvider, useParams } from 'react-router'
import { describe, expect, it } from 'vitest'
import { simularApi } from '../../../pruebas/ayudas'
import { PantallaDeBandeja } from '../bandejas/PantallaDeBandeja'
import { AREAS, AREA_TESORERIA, cuenta, elemento, expedienteDeGestion, pagina } from '../datosDePrueba'
import { PantallaDeObservar } from './PantallaDeObservar'
import { PantallaDeVerificarYDerivar } from './PantallaDeVerificarYDerivar'

const RELACION = 'Relación con el estudiante verificada con los registros de la institución'

/** Muestra la bandeja y las pantallas 57 y 56 en sus rutas reales para recorrer cada acción de mesa de partes hasta el aviso (RNF-27). */
function mostrar() {
  let enRevision = true
  const api = simularApi({
    'GET /cuenta': () => Response.json(cuenta('mesa_partes')),
    'GET /gestion/alertas': () => Response.json({ porVencer: 0, vencidos: 0 }),
    'GET /gestion/bandeja': () => Response.json(pagina(enRevision ? [elemento('2026-000007', { id: 'e1' })] : [])),
    'GET /gestion/areas': () => Response.json(AREAS),
    'GET /gestion/expedientes/e1': () => Response.json(expedienteDeGestion()),
    'POST /gestion/expedientes/e1/verificar-y-derivar': () => {
      enRevision = false
      return Response.json(expedienteDeGestion({ estado: 'derivado', version: 2 }))
    },
    'POST /gestion/expedientes/e1/observar': () => {
      enRevision = false
      return Response.json(expedienteDeGestion({ estado: 'observado', version: 2 }))
    },
  })
  function Verificar() {
    return <PantallaDeVerificarYDerivar cliente={api.cliente} expedienteId={useParams().expedienteId ?? ''} />
  }
  function Observar() {
    return <PantallaDeObservar cliente={api.cliente} expedienteId={useParams().expedienteId ?? ''} />
  }
  const enrutador = createMemoryRouter(
    [
      { path: '/institucion/bandeja', element: <PantallaDeBandeja cliente={api.cliente} /> },
      { path: '/institucion/expedientes/:expedienteId/verificar', element: <Verificar /> },
      { path: '/institucion/expedientes/:expedienteId/observar', element: <Observar /> },
    ],
    { initialEntries: ['/institucion/expedientes/e1/verificar'] },
  )
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })}>
      <RouterProvider router={enrutador} />
    </QueryClientProvider>,
  )
  return { api, enrutador }
}

async function marcar(usuario: ReturnType<typeof userEvent.setup>, requisito: string, valor: 'Conforme' | 'No conforme') {
  await usuario.click(within(await screen.findByRole('group', { name: requisito })).getByRole('radio', { name: valor }))
}

describe('flujo de gestión de mesa de partes (RNF-27)', () => {
  it('al derivar vuelve a la bandeja con el aviso y sin el expediente derivado', async () => {
    const usuario = userEvent.setup()
    const { enrutador } = mostrar()
    await marcar(usuario, 'Solicitud firmada', 'Conforme')
    await marcar(usuario, RELACION, 'Conforme')

    await usuario.click(screen.getByRole('button', { name: 'Derivar el expediente' }))

    await waitFor(() => expect(enrutador.state.location.pathname).toBe('/institucion/bandeja'))
    expect(await screen.findByText('El expediente 2026-000007 se derivó a Secretaría.')).toBeInTheDocument()
    await waitFor(() => expect(screen.queryByRole('link', { name: '2026-000007' })).not.toBeInTheDocument())
  })

  it('un desvío lo dice en el aviso', async () => {
    const usuario = userEvent.setup()
    mostrar()
    await marcar(usuario, 'Solicitud firmada', 'Conforme')
    await marcar(usuario, RELACION, 'Conforme')
    await usuario.selectOptions(screen.getByLabelText('Derivar a'), AREA_TESORERIA)
    await usuario.type(screen.getByLabelText('Motivo del desvío'), 'El trámite lleva un cobro pendiente.')

    await usuario.click(screen.getByRole('button', { name: 'Derivar el expediente' }))

    expect(await screen.findByText('El expediente 2026-000007 se derivó a Tesorería como desvío de la ruta sugerida.')).toBeInTheDocument()
  })

  it('el aviso se limpia del historial para que no reaparezca al recargar', async () => {
    const usuario = userEvent.setup()
    const { enrutador } = mostrar()
    await marcar(usuario, 'Solicitud firmada', 'Conforme')
    await marcar(usuario, RELACION, 'Conforme')

    await usuario.click(screen.getByRole('button', { name: 'Derivar el expediente' }))

    await screen.findByText('El expediente 2026-000007 se derivó a Secretaría.')
    await waitFor(() => expect(enrutador.state.location.state).toBeNull())
  })

  it('un requisito no conforme lleva a observar con ese requisito marcado y al observar vuelve a la bandeja con el aviso', async () => {
    const usuario = userEvent.setup()
    const { api, enrutador } = mostrar()
    await marcar(usuario, 'Solicitud firmada', 'No conforme')
    await marcar(usuario, RELACION, 'Conforme')

    await usuario.click(screen.getByRole('link', { name: 'Observar con los requisitos no conformes' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Observar el expediente' })).toBeInTheDocument()
    expect(screen.getByRole('checkbox', { name: 'Solicitud firmada' })).toBeChecked()
    await usuario.type(screen.getByLabelText('Motivo de la observación'), 'La solicitud no tiene firma.')
    await usuario.click(screen.getByRole('button', { name: 'Observar el expediente' }))

    await waitFor(() => expect(enrutador.state.location.pathname).toBe('/institucion/bandeja'))
    expect(await screen.findByText('Observó el expediente 2026-000007. El administrado recibirá el aviso en su casilla.')).toBeInTheDocument()
    expect(await api.cuerpoDe('POST /gestion/expedientes/e1/observar')).toEqual({
      versionEsperada: 1,
      motivo: 'La solicitud no tiene firma.',
      requisitosObservados: ['r1'],
    })
  })
})
