import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import type { components } from '../../../api/esquema'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeActivacionDeInvitacion } from './PantallaDeActivacionDeInvitacion'

type Invitacion = components['schemas']['Invitacion']

const CONSULTAR = 'POST /invitaciones/consultar'
const ACTIVAR = 'POST /invitaciones/activar'
const SESION = 'GET /auth/sesion'
const CERRAR = 'POST /auth/cerrar-sesion'

const INVITACION: Invitacion = {
  institucion: { nombre: 'I.E. Demo Los Andes', tipo: 'publica', subdominio: 'losandes', colorInstitucional: '#1F4E79' },
  rol: 'responsable_area',
  nombres: 'Carlos Huamaní Rojas',
  correoEnmascarado: 'c••••@gmail.com',
  requiereDatosPersonales: false,
  requiereSesion: true,
}

beforeEach(() => {
  window.history.replaceState(null, '', '/invitacion#token=abc123')
})

afterEach(() => {
  window.history.replaceState(null, '', '/')
})

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [CONSULTAR]: () => Response.json(INVITACION),
    [SESION]: () => problema(401, 'no_autenticado'),
    [CERRAR]: () => new Response(null, { status: 204 }),
    ...respuestas,
  })
  renderizar(<PantallaDeActivacionDeInvitacion cliente={api.cliente} />, { ruta: '/invitacion' })
  return api
}

const SESION_ACTIVA = { estado: 'activa', nombres: 'Carlos Huamaní Rojas', roles: ['administrado'], tieneCasilla: true }

/** Pantalla 19 (T126, FR-028, FR-048; ampliación P049): activar una invitación de personal con una cuenta existente. */
describe('PantallaDeActivacionDeInvitacion: persona con cuenta existente', () => {
  it('sin sesión pide iniciar sesión, no pide DNI ni celular y no llama a activar', async () => {
    const api = mostrar()

    expect(await screen.findByText('INVITACIÓN PARA UNA CUENTA EXISTENTE')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Agregue el perfil de personal a su cuenta' })).toBeInTheDocument()
    expect(screen.getByText('Rol: Responsable de área')).toBeInTheDocument()
    expect(await screen.findByText(/Este correo ya tiene una cuenta en la institución\. Para activar el perfil de personal, inicie sesión/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Iniciar sesión' })).toHaveAttribute('href', '/ingresar')
    expect(screen.queryByLabelText('DNI')).not.toBeInTheDocument()
    expect(api.veces(ACTIVAR)).toBe(0)
  })

  it('una sesión que aún no terminó el segundo factor se trata como sin sesión', async () => {
    mostrar({ [SESION]: () => Response.json({ estado: 'pendiente_segundo_factor', roles: [] }) })

    expect(await screen.findByRole('link', { name: 'Iniciar sesión' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Activar perfil de personal' })).not.toBeInTheDocument()
  })

  it('con la sesión de la cuenta ofrece activar el perfil y no pide DNI ni celular', async () => {
    mostrar({ [SESION]: () => Response.json(SESION_ACTIVA) })

    expect(await screen.findByRole('button', { name: 'Activar perfil de personal' })).toBeEnabled()
    expect(screen.getByText(/No le pediremos DNI ni celular, y su casilla y sus datos no cambian\./)).toBeInTheDocument()
    expect(screen.getByText(/Sesión iniciada con la cuenta de c••••@gmail\.com/)).toBeInTheDocument()
    expect(screen.getByText(/El segundo factor es obligatorio para el personal/)).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Iniciar sesión' })).not.toBeInTheDocument()
  })

  it('activa con solo el token y sigue el destino que indica la sesión', async () => {
    const usuario = userEvent.setup()
    const api = mostrar({
      [SESION]: () => Response.json(SESION_ACTIVA),
      [ACTIVAR]: () => Response.json({ estado: 'pendiente_configurar_segundo_factor', roles: ['administrado', 'responsable_area'] }),
    })

    await usuario.click(await screen.findByRole('button', { name: 'Activar perfil de personal' }))

    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent('/seguridad/segundo-factor'))
    expect(await api.cuerpoDe(ACTIVAR)).toEqual({ token: 'abc123' })
  })

  it('con el segundo factor ya configurado entra al panel de la institución', async () => {
    const usuario = userEvent.setup()
    mostrar({
      [SESION]: () => Response.json(SESION_ACTIVA),
      [ACTIVAR]: () => Response.json({ estado: 'activa', roles: ['administrado', 'responsable_area'] }),
    })

    await usuario.click(await screen.findByRole('button', { name: 'Activar perfil de personal' }))

    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent('/institucion'))
  })

  it('mientras activa, el botón queda ocupado para evitar envíos dobles', async () => {
    const usuario = userEvent.setup()
    const api = mostrar({ [SESION]: () => Response.json(SESION_ACTIVA), [ACTIVAR]: () => new Promise<Response>(() => undefined) })

    await usuario.click(await screen.findByRole('button', { name: 'Activar perfil de personal' }))

    const ocupado = await screen.findByRole('button', { name: 'Activando el perfil…' })
    expect(ocupado).toHaveAttribute('aria-busy', 'true')
    expect(ocupado).toBeDisabled()
    expect(api.veces(ACTIVAR)).toBe(1)
  })

  it('una invitación que no corresponde a la cuenta lo explica, avisa de la auditoría y permite cerrar sesión', async () => {
    const usuario = userEvent.setup()
    const api = mostrar({
      [SESION]: () => Response.json(SESION_ACTIVA),
      [ACTIVAR]: () => problema(403, 'invitacion_no_corresponde'),
    })

    await usuario.click(await screen.findByRole('button', { name: 'Activar perfil de personal' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Esta invitación no corresponde a la cuenta con la que inició sesión. Cierre sesión e ingrese con la cuenta cuyo correo recibió la invitación. El intento queda registrado en la auditoría.',
    )
    expect(screen.queryByRole('button', { name: 'Activar perfil de personal' })).not.toBeInTheDocument()

    await usuario.click(screen.getByRole('button', { name: 'Cerrar sesión' }))
    await waitFor(() => expect(api.veces(CERRAR)).toBe(1))
  })

  it('si la sesión venció al activar, vuelve a pedir iniciar sesión', async () => {
    const usuario = userEvent.setup()
    mostrar({ [SESION]: () => Response.json(SESION_ACTIVA), [ACTIVAR]: () => problema(401, 'no_autenticado') })

    await usuario.click(await screen.findByRole('button', { name: 'Activar perfil de personal' }))

    expect(await screen.findByRole('link', { name: 'Iniciar sesión' })).toBeInTheDocument()
  })

  it('un fallo inesperado se informa con un aviso y se puede volver a intentar', async () => {
    const usuario = userEvent.setup()
    mostrar({ [SESION]: () => Response.json(SESION_ACTIVA), [ACTIVAR]: () => problema(500, 'error') })

    await usuario.click(await screen.findByRole('button', { name: 'Activar perfil de personal' }))

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Activar perfil de personal' })).toBeEnabled()
  })
})
