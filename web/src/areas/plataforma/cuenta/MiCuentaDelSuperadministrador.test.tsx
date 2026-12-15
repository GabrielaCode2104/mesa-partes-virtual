import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { describe, expect, it, vi } from 'vitest'
import { crearClienteDeApi } from '../../../api/cliente'
import type { components } from '../../../api/esquema'
import { simularApi } from '../../../pruebas/ayudas'
import { RUTAS } from '../../../rutas/areas'
import { crearRutas } from '../../../rutas/rutas'

type Cuenta = components['schemas']['Cuenta']

const CUENTA_DEL_SUPERADMINISTRADOR: Cuenta = {
  dniEnmascarado: '****4567',
  nombres: 'Rosa Elena Paredes Díaz',
  correoEnmascarado: 'r********@plataforma.pe',
  correoVerificado: true,
  segundoFactorActivo: true,
  segundoFactorObligatorio: true,
  roles: ['superadministrador'],
}

function abrir(cuenta: Cuenta | null) {
  const api = simularApi({
    'GET /cuenta': () =>
      cuenta === null
        ? new Response(JSON.stringify({ type: 'about:blank', title: 'x', status: 401, codigo: 'no_autenticado' }), {
            status: 401,
            headers: { 'Content-Type': 'application/problem+json' },
          })
        : Response.json(cuenta),
    'PUT /cuenta/contrasena': () => new Response(null, { status: 204 }),
    'GET /instituciones': () => Response.json({ instituciones: [], total: 0 }),
  })
  const consultas = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  const enrutador = createMemoryRouter(crearRutas('plataforma', api.cliente), { initialEntries: [RUTAS.plataforma.cuenta] })
  render(
    <QueryClientProvider client={consultas}>
      <RouterProvider router={enrutador} />
    </QueryClientProvider>,
  )
  return { api, enrutador }
}

/** T522 (FR-336): un servidor que no responde no deja la pantalla en «Cargando…» sin fin. */
describe('Mi cuenta del superadministrador con un servidor que no responde (T522)', () => {
  it('pasado el tiempo máximo muestra un mensaje comprensible y «Reintentar», y reintentar vuelve a pedir la cuenta', async () => {
    let intentos = 0
    const red = vi.fn<typeof fetch>(() => {
      intentos++
      return intentos === 1 ? new Promise<Response>(() => undefined) : Promise.resolve(Response.json(CUENTA_DEL_SUPERADMINISTRADOR))
    })
    const cliente = crearClienteDeApi({ baseUrl: 'http://institucion.prueba/api', fetch: red, tiempoMaximoMs: 30 })
    const consultas = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
    const enrutador = createMemoryRouter(crearRutas('plataforma', cliente), { initialEntries: [RUTAS.plataforma.cuenta] })
    render(
      <QueryClientProvider client={consultas}>
        <RouterProvider router={enrutador} />
      </QueryClientProvider>,
    )

    expect(screen.getByText('Cargando su cuenta…')).toBeInTheDocument()
    expect(await screen.findByText(/tardó demasiado/)).toBeInTheDocument()
    expect(screen.queryByText('Cargando su cuenta…')).toBeNull()

    await userEvent.click(screen.getByRole('button', { name: 'Reintentar' }))

    expect(await screen.findByRole('region', { name: 'Mis datos' })).toBeInTheDocument()
  })
})

/** T512 (enmienda 32, FR-324, diferible): «Mi cuenta» del superadministrador en el acceso de plataforma. */
describe('Mi cuenta del superadministrador (T512)', () => {
  it('muestra sus datos protegidos, el cambio de contraseña y el cierre de sesión', async () => {
    abrir(CUENTA_DEL_SUPERADMINISTRADOR)

    expect(await screen.findByRole('heading', { level: 1, name: 'Mi cuenta' })).toBeInTheDocument()
    const datos = await screen.findByRole('region', { name: 'Mis datos' })
    expect(within(datos).getByText('Rosa Elena Paredes Díaz')).toBeInTheDocument()
    expect(within(datos).getByText('****4567')).toBeInTheDocument()
    expect(within(datos).getByText('r********@plataforma.pe')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Cambiar la contraseña' })).toBeInTheDocument()
    expect(within(screen.getByRole('banner')).getByRole('button', { name: 'Cerrar sesión' })).toBeInTheDocument()
  })

  it('no manda a la persona a comunicarse con una institución, porque un superadministrador no pertenece a ninguna', async () => {
    abrir(CUENTA_DEL_SUPERADMINISTRADOR)

    await screen.findByRole('region', { name: 'Mis datos' })

    expect(screen.queryByText(/comuníquese con la institución/)).not.toBeInTheDocument()
  })

  it('permite abrir el formulario para cambiar la contraseña', async () => {
    const usuario = userEvent.setup()
    abrir(CUENTA_DEL_SUPERADMINISTRADOR)

    await usuario.click(await screen.findByRole('button', { name: 'Cambiar la contraseña' }))

    expect(await screen.findByLabelText('Contraseña actual')).toBeInTheDocument()
    expect(screen.getByLabelText('Código de la aplicación autenticadora')).toBeInTheDocument()
  })

  it('el encabezado ofrece «Mi cuenta» con sesión y lleva a la pantalla', async () => {
    const usuario = userEvent.setup()
    const { enrutador } = abrir(CUENTA_DEL_SUPERADMINISTRADOR)
    await screen.findByRole('heading', { level: 1, name: 'Mi cuenta' })
    await enrutador.navigate(RUTAS.plataforma.inicio)

    await usuario.click(await screen.findByRole('link', { name: 'Mi cuenta' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Mi cuenta' })).toBeInTheDocument()
    expect(enrutador.state.location.pathname).toBe(RUTAS.plataforma.cuenta)
  })

  it.each([['administrado'], ['mesa_partes'], ['responsable_area'], ['director'], ['administrador_institucion']] as const)(
    'una cuenta con el rol %s no ve la pantalla y vuelve a ingresar',
    async (rol) => {
      const { enrutador } = abrir({ ...CUENTA_DEL_SUPERADMINISTRADOR, roles: [rol] })

      await screen.findByText(/Ingrese a la plataforma/)

      expect(screen.queryByText('Rosa Elena Paredes Díaz')).not.toBeInTheDocument()
      expect(screen.queryByRole('heading', { level: 1, name: 'Mi cuenta' })).not.toBeInTheDocument()
      expect(enrutador.state.location.pathname).toBe(RUTAS.administrado.ingresar)
    },
  )

  it('sin sesión lleva a ingresar', async () => {
    const { enrutador } = abrir(null)

    await screen.findByText(/Ingrese a la plataforma/)

    expect(enrutador.state.location.pathname).toBe(RUTAS.administrado.ingresar)
  })
})
