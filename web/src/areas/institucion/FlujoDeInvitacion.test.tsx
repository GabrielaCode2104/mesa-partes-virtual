import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { describe, expect, it } from 'vitest'
import { simularApi } from '../../pruebas/ayudas'
import { PantallaDeInvitarPersonal } from './PantallaDeInvitarPersonal'
import { PantallaDePersonal } from './PantallaDePersonal'

const ID_MARCO = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b60'

/** Muestra las dos pantallas en sus rutas reales para recorrer el flujo completo de invitar (T167, escenario 18). */
function mostrar() {
  let invitado = false
  const api = simularApi({
    'GET /admin/areas': () => Response.json([{ id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b51', nombre: 'Secretaría', activa: true }]),
    'GET /admin/personal': () =>
      Response.json([
        { usuarioId: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b44', nombres: 'Rosa Mendoza', rol: 'administrador_institucion', estado: 'activo', segundoFactorActivo: true, esUsted: true },
        ...(invitado
          ? [{ usuarioId: ID_MARCO, nombres: 'Marco Quispe Salas', rol: 'mesa_partes', areaNombre: 'Secretaría', estado: 'invitado', segundoFactorActivo: false, esUsted: false }]
          : []),
      ]),
    'GET /admin/horario': () => Response.json({ tramos: [] }),
    'GET /admin/dias-inhabiles': () => Response.json([]),
    'POST /admin/personal': () => {
      invitado = true
      return Response.json(
        { usuarioId: ID_MARCO, nombres: 'Marco Quispe Salas', rol: 'mesa_partes', estado: 'invitado', segundoFactorActivo: false },
        { status: 201 },
      )
    },
  })
  const enrutador = createMemoryRouter(
    [
      { path: '/institucion', element: <PantallaDePersonal cliente={api.cliente} /> },
      { path: '/institucion/personal/invitar', element: <PantallaDeInvitarPersonal cliente={api.cliente} /> },
    ],
    { initialEntries: ['/institucion/personal/invitar'] },
  )
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })}>
      <RouterProvider router={enrutador} />
    </QueryClientProvider>,
  )
  return { api, enrutador }
}

async function invitarAMarco() {
  const usuario = userEvent.setup()
  await usuario.type(await screen.findByLabelText('Nombres y apellidos'), 'Marco Quispe Salas')
  await usuario.type(screen.getByLabelText('Correo electrónico'), 'marco.quispe@losandes.edu.pe')
  await usuario.click(screen.getByRole('button', { name: 'Enviar invitación' }))
}

describe('flujo de invitar personal (T167)', () => {
  it('al enviar la invitación vuelve a la lista con el aviso de éxito y la persona nueva como INVITADA', async () => {
    const { enrutador } = mostrar()

    await invitarAMarco()

    expect(await screen.findByRole('heading', { name: 'Personal de la institución' })).toBeInTheDocument()
    expect(enrutador.state.location.pathname).toBe('/institucion')
    expect(await screen.findByText(/Invitación enviada a marco\.quispe@losandes\.edu\.pe/)).toBeInTheDocument()
    expect(await screen.findByText('Marco Quispe Salas')).toBeInTheDocument()
    expect(screen.getAllByText('INVITADO').length).toBeGreaterThan(0)
  })

  it('el aviso no se queda en el historial: al volver a cargar la lista ya no aparece', async () => {
    const { enrutador } = mostrar()
    await invitarAMarco()
    await screen.findByText(/Invitación enviada a/)

    await waitFor(() => expect(enrutador.state.location.state).toBeNull())
  })
})
