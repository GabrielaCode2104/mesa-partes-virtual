import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor } from '@testing-library/react'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { describe, expect, it } from 'vitest'
import { problema, simularApi } from '../../pruebas/ayudas'
import { cuenta } from './datosDePrueba'
import { GuardiaDelPersonal } from './GuardiaDelPersonal'

function mostrar(respuesta: () => Response | Promise<Response>) {
  const api = simularApi({ 'GET /cuenta': respuesta })
  const enrutador = createMemoryRouter(
    [
      { element: <GuardiaDelPersonal cliente={api.cliente} />, children: [{ path: '/institucion/bandeja', element: <p>Contenido del personal</p> }] },
      { path: '/institucion', element: <p>Panel de administración</p> },
      { path: '/casilla', element: <p>Casilla del administrado</p> },
      { path: '/ingresar', element: <p>Inicio de sesión</p> },
    ],
    { initialEntries: ['/institucion/bandeja'] },
  )
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <RouterProvider router={enrutador} />
    </QueryClientProvider>,
  )
  return enrutador
}

/** Guardia del área del personal (T291): solo mesa de partes, responsable de área y director ven la bandeja y los expedientes. */
describe('GuardiaDelPersonal', () => {
  it('mientras conoce el rol de la persona avisa con un estado ocupado y no muestra el contenido', () => {
    mostrar(() => new Promise<Response>(() => undefined))

    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true')
    expect(screen.queryByText('Contenido del personal')).not.toBeInTheDocument()
  })

  it.each(['mesa_partes', 'responsable_area', 'director'] as const)('el rol %s ve el contenido', async (rol) => {
    mostrar(() => Response.json(cuenta(rol)))

    expect(await screen.findByText('Contenido del personal')).toBeInTheDocument()
  })

  it('el administrador de la institución vuelve a su panel', async () => {
    const enrutador = mostrar(() => Response.json({ ...cuenta('mesa_partes'), roles: ['administrador_institucion'] }))

    expect(await screen.findByText('Panel de administración')).toBeInTheDocument()
    expect(enrutador.state.location.pathname).toBe('/institucion')
  })

  it('quien solo es administrado va a su casilla', async () => {
    mostrar(() => Response.json({ ...cuenta('mesa_partes'), roles: ['administrado'] }))

    expect(await screen.findByText('Casilla del administrado')).toBeInTheDocument()
  })

  it('sin sesión lleva a iniciar sesión', async () => {
    mostrar(() => problema(401, 'no_autenticado'))

    expect(await screen.findByText('Inicio de sesión')).toBeInTheDocument()
  })

  it('si falla la carga ofrece reintentar y no muestra el contenido', async () => {
    mostrar(() => problema(500, 'desconocido'))

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByRole('button', { name: /Reintentar|Intentar de nuevo/ })).toBeInTheDocument())
    expect(screen.queryByText('Contenido del personal')).not.toBeInTheDocument()
  })
})
