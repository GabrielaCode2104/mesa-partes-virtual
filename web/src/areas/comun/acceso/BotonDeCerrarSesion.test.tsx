import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { BotonDeCerrarSesion } from './BotonDeCerrarSesion'

/*
 * T146 (FR-018): cerrar sesión desde el encabezado de la plataforma y desde Mi cuenta.
 */

const CERRAR = 'POST /auth/cerrar-sesion'

function mostrar(respuestas: Parameters<typeof simularApi>[0]) {
  const api = simularApi(respuestas)
  renderizar(<BotonDeCerrarSesion cliente={api.cliente} />, { ruta: '/plataforma' })
  return api
}

/** RNF-17 (T154): en el encabezado el botón nunca se parte; en celular es «Salir» con ícono y en escritorio «Cerrar sesión». */
describe('BotonDeCerrarSesion compacto (encabezado)', () => {
  function mostrarCompacto() {
    const api = simularApi({ [CERRAR]: () => new Response(null, { status: 204 }) })
    renderizar(<BotonDeCerrarSesion cliente={api.cliente} compacto />, { ruta: '/casilla' })
  }

  it('siempre se llama «Cerrar sesión» para los lectores de pantalla', () => {
    mostrarCompacto()
    expect(screen.getByRole('button', { name: 'Cerrar sesión' })).toHaveAttribute('aria-label', 'Cerrar sesión')
  })

  it('muestra «Salir» en celular y «Cerrar sesión» en escritorio, con un ícono decorativo', () => {
    mostrarCompacto()
    const boton = screen.getByRole('button', { name: 'Cerrar sesión' })

    expect(within(boton).getByText('Salir')).toHaveClass('md:hidden')
    expect(within(boton).getByText('Cerrar sesión')).toHaveClass('hidden', 'md:inline')
    expect(boton.querySelector('svg')).toHaveAttribute('aria-hidden', 'true')
  })

  it('no se parte en dos líneas', () => {
    mostrarCompacto()
    expect(screen.getByRole('button', { name: 'Cerrar sesión' })).toHaveClass('whitespace-nowrap', 'shrink-0')
  })

  it('sin la opción compacta conserva el texto completo (Mi cuenta)', () => {
    const api = simularApi({})
    renderizar(<BotonDeCerrarSesion cliente={api.cliente} />, { ruta: '/cuenta' })
    expect(screen.queryByText('Salir')).toBeNull()
    expect(screen.getByRole('button', { name: 'Cerrar sesión' })).toBeInTheDocument()
  })
})

describe('BotonDeCerrarSesion', () => {
  it('llama a cerrar-sesion con el encabezado CSRF y lleva a /ingresar', async () => {
    const api = mostrar({ [CERRAR]: () => new Response(null, { status: 204 }) })
    const usuario = userEvent.setup()

    await usuario.click(screen.getByRole('button', { name: 'Cerrar sesión' }))

    expect(await screen.findByTestId('ruta')).toHaveTextContent('/ingresar')
    expect(api.veces(CERRAR)).toBe(1)
    expect(api.solicitudDe(CERRAR).headers.get('X-Requested-With')).toBe('mpv')
  })

  it('descarta la caché de consultas: no queda ningún dato de la sesión anterior', async () => {
    const api = simularApi({ [CERRAR]: () => new Response(null, { status: 204 }) })
    const consultas = new QueryClient()
    consultas.setQueryData(['plataforma', 'instituciones'], { instituciones: [] })
    render(
      <QueryClientProvider client={consultas}>
        <MemoryRouter initialEntries={['/plataforma']}>
          <Routes>
            <Route path="/plataforma" element={<BotonDeCerrarSesion cliente={api.cliente} />} />
            <Route path="/ingresar" element={<p>Pantalla de ingreso</p>} />
          </Routes>
        </MemoryRouter>
      </QueryClientProvider>,
    )
    const usuario = userEvent.setup()

    await usuario.click(screen.getByRole('button', { name: 'Cerrar sesión' }))

    expect(await screen.findByText('Pantalla de ingreso')).toBeInTheDocument()
    expect(consultas.getQueryData(['plataforma', 'instituciones'])).toBeUndefined()
  })

  it('si la API falla no abandona la pantalla: informa el error y permite reintentar', async () => {
    let intento = 0
    const api = mostrar({
      [CERRAR]: () => (++intento === 1 ? problema(500, 'desconocido') : new Response(null, { status: 204 })),
    })
    const usuario = userEvent.setup()

    await usuario.click(screen.getByRole('button', { name: 'Cerrar sesión' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('No pudimos cerrar la sesión')
    expect(screen.getByTestId('ruta')).toHaveTextContent('/plataforma')

    await usuario.click(screen.getByRole('button', { name: 'Cerrar sesión' }))
    expect(await screen.findByTestId('ruta')).toHaveTextContent('/ingresar')
    expect(api.veces(CERRAR)).toBe(2)
  })

  it('mientras cierra la sesión el botón queda ocupado', async () => {
    mostrar({ [CERRAR]: () => new Promise<Response>(() => undefined) })
    const usuario = userEvent.setup()

    await usuario.click(screen.getByRole('button', { name: 'Cerrar sesión' }))

    expect(await screen.findByRole('button', { name: 'Cerrar sesión' })).toHaveAttribute('aria-busy', 'true')
  })
})
