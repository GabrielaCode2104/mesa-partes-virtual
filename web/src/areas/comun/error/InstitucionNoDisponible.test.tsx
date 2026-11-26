import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { RouterProvider } from 'react-router'
import { describe, expect, it, vi } from 'vitest'
import { ErrorDeApi } from '../../../api/errores'
import { problema, simularApi } from '../../../pruebas/ayudas'
import { crearEnrutadorEnMemoria } from '../../../rutas/rutas'
import { InstitucionNoDisponible } from './InstitucionNoDisponible'

describe('InstitucionNoDisponible', () => {
  it('si la institución no existe, lo dice y orienta a revisar la dirección', () => {
    render(<InstitucionNoDisponible error={new ErrorDeApi(404, 'institucion_no_encontrada')} />)

    expect(screen.getByRole('heading', { level: 1, name: 'No encontramos esta institución' })).toBeInTheDocument()
    expect(screen.getByText('NO REGISTRADA')).toBeInTheDocument()
    expect(screen.getByText(/Revise que la dirección esté bien escrita/)).toBeInTheDocument()
  })

  it('si la institución no existe, aclara qué verá quien acceda a una institución desactivada (pantalla 12 del prototipo)', () => {
    render(<InstitucionNoDisponible error={new ErrorDeApi(404, 'institucion_no_encontrada')} />)

    expect(
      screen.getByText(
        'Si la institución existe pero no está disponible, verá un aviso similar y no podrá ingresar ni registrarse hasta que se reactive.',
      ),
    ).toBeInTheDocument()
  })

  it('si la institución está desactivada, explica que no se puede ingresar ni registrarse hasta que se reactive', () => {
    render(<InstitucionNoDisponible error={new ErrorDeApi(403, 'institucion_no_disponible')} />)

    expect(screen.getByRole('heading', { level: 1, name: 'Esta institución no está disponible por ahora' })).toBeInTheDocument()
    expect(screen.getByText('NO DISPONIBLE')).toBeInTheDocument()
    expect(screen.getByText(/no podrá ingresar ni registrarse hasta que se reactive/i)).toBeInTheDocument()
  })

  it('ante un fallo de conexión permite reintentar y no afirma que la institución no exista', async () => {
    const reintentar = vi.fn()
    render(<InstitucionNoDisponible error={new ErrorDeApi(0, 'sin_conexion')} alReintentar={reintentar} />)

    expect(screen.getByRole('heading', { level: 1, name: 'No pudimos abrir esta institución' })).toBeInTheDocument()
    expect(screen.queryByText('NO REGISTRADA')).not.toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Reintentar' }))
    expect(reintentar).toHaveBeenCalledOnce()
  })

  it('ofrece ir al sitio principal', () => {
    render(<InstitucionNoDisponible error={new ErrorDeApi(404, 'institucion_no_encontrada')} />)

    expect(screen.getByRole('link', { name: 'Ir a mesadepartesvirtual.win' })).toHaveAttribute('href', 'https://mesadepartesvirtual.win')
  })
})

describe('rutas de una institución que no se puede abrir', () => {
  it('el subdominio desconocido muestra la pantalla 12 en lugar de la aplicación', async () => {
    const api = simularApi({ 'GET /institucion/actual': () => problema(404, 'institucion_no_encontrada') })
    const consultas = new QueryClient({ defaultOptions: { queries: { retry: false } } })

    render(
      <QueryClientProvider client={consultas}>
        <RouterProvider router={crearEnrutadorEnMemoria('institucion', '/', api.cliente)} />
      </QueryClientProvider>,
    )

    expect(await screen.findByRole('heading', { level: 1, name: 'No encontramos esta institución' })).toBeInTheDocument()
    expect(screen.queryByRole('navigation', { name: 'Navegación principal' })).not.toBeInTheDocument()
  })
})
