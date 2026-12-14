import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import type { components } from '../../../api/esquema'
import { guardarInvitacionPendiente, VIGENCIA_DE_LA_INVITACION_PENDIENTE_MS } from '../../../api/invitacionPendiente'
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
  window.sessionStorage.clear()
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
  it('sin sesión pide iniciar sesión, no pide el DNI y no llama a activar', async () => {
    const api = mostrar()

    expect(await screen.findByText('INVITACIÓN PARA UNA CUENTA EXISTENTE')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Agregue el perfil de personal a su cuenta' })).toBeInTheDocument()
    expect(screen.getByText('Rol').nextElementSibling).toHaveTextContent('Responsable de área')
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

  it('con la sesión de la cuenta ofrece activar el perfil, no pide el DNI y no menciona el celular (enmienda 30)', async () => {
    mostrar({ [SESION]: () => Response.json(SESION_ACTIVA) })

    expect(await screen.findByRole('button', { name: 'Activar perfil de personal' })).toBeEnabled()
    expect(screen.getByText(/No le pediremos su DNI, y su casilla y sus datos no cambian\./)).toBeInTheDocument()
    expect(screen.queryByText(/celular/i)).not.toBeInTheDocument()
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

    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent('/institucion/bandeja'))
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

/** T160 (P076, FR-048, RNF-12): tras iniciar sesión, la persona vuelve sola a la activación con el token guardado de forma temporal. */
describe('PantallaDeActivacionDeInvitacion: regreso automático tras iniciar sesión', () => {
  const CLAVE_GUARDADA = () => window.sessionStorage.key(0) ?? ''
  const guardado = () => window.sessionStorage.getItem(CLAVE_GUARDADA()) ?? ''

  it('anuncia que volverá a la activación sin abrir el enlace otra vez', async () => {
    mostrar()

    expect(await screen.findByText(/Al terminar volverá aquí para activar el perfil, sin abrir el enlace otra vez\./)).toBeInTheDocument()
  })

  it('sin sesión deja el token solo en sessionStorage: ni en localStorage ni en la dirección', async () => {
    mostrar()
    await screen.findByRole('link', { name: 'Iniciar sesión' })

    expect(window.sessionStorage.length).toBe(1)
    expect(guardado()).toContain('abc123')
    expect(window.localStorage.length).toBe(0)
    expect(window.location.href).not.toContain('abc123')
    expect(window.location.hash).toBe('')
  })

  it('con el token guardado y sin fragmento consulta la invitación con ese token y la activa sin abrir el enlace', async () => {
    const usuario = userEvent.setup()
    guardarInvitacionPendiente('guardado456')
    window.history.replaceState(null, '', '/invitacion')
    const api = mostrar({
      [SESION]: () => Response.json(SESION_ACTIVA),
      [ACTIVAR]: () => Response.json({ estado: 'activa', roles: ['administrado', 'responsable_area'] }),
    })

    await usuario.click(await screen.findByRole('button', { name: 'Activar perfil de personal' }))

    expect(await api.cuerpoDe(CONSULTAR)).toEqual({ token: 'guardado456' })
    expect(await api.cuerpoDe(ACTIVAR)).toEqual({ token: 'guardado456' })
    expect(api.solicitudDe(CONSULTAR).url).not.toContain('guardado456')
  })

  it('al activar el perfil borra el token guardado', async () => {
    const usuario = userEvent.setup()
    guardarInvitacionPendiente('abc123')
    mostrar({
      [SESION]: () => Response.json(SESION_ACTIVA),
      [ACTIVAR]: () => Response.json({ estado: 'activa', roles: ['administrado', 'responsable_area'] }),
    })

    await usuario.click(await screen.findByRole('button', { name: 'Activar perfil de personal' }))

    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent('/institucion/bandeja'))
    expect(window.sessionStorage.length).toBe(0)
  })

  it('si la invitación ya no es válida al consultarla borra el token guardado', async () => {
    guardarInvitacionPendiente('guardado456')
    window.history.replaceState(null, '', '/invitacion')
    mostrar({ [CONSULTAR]: () => problema(404, 'invitacion_invalida') })

    expect(await screen.findByRole('heading', { name: 'Esta invitación ya no es válida' })).toBeInTheDocument()
    await waitFor(() => expect(window.sessionStorage.length).toBe(0))
  })

  it('si la API la invalida al activar borra el token guardado', async () => {
    const usuario = userEvent.setup()
    guardarInvitacionPendiente('abc123')
    mostrar({ [SESION]: () => Response.json(SESION_ACTIVA), [ACTIVAR]: () => problema(404, 'invitacion_invalida') })

    await usuario.click(await screen.findByRole('button', { name: 'Activar perfil de personal' }))

    expect(await screen.findByRole('heading', { name: 'Esta invitación ya no es válida' })).toBeInTheDocument()
    await waitFor(() => expect(window.sessionStorage.length).toBe(0))
  })

  it('un token guardado que ya venció no se usa', async () => {
    guardarInvitacionPendiente('vencido789', Date.now() - VIGENCIA_DE_LA_INVITACION_PENDIENTE_MS - 1000)
    window.history.replaceState(null, '', '/invitacion')
    const api = mostrar()

    expect(await screen.findByRole('heading', { name: 'Esta invitación ya no es válida' })).toBeInTheDocument()
    expect(api.veces(CONSULTAR)).toBe(0)
    expect(window.sessionStorage.length).toBe(0)
  })

  it('un enlace nuevo reemplaza al token guardado', async () => {
    guardarInvitacionPendiente('viejo000')
    const api = mostrar() // el fragmento trae abc123

    await screen.findByRole('link', { name: 'Iniciar sesión' })

    expect(await api.cuerpoDe(CONSULTAR)).toEqual({ token: 'abc123' })
    expect(window.sessionStorage.length).toBe(1)
    expect(guardado()).toContain('abc123')
    expect(guardado()).not.toContain('viejo000')
  })

  it('si la invitación no corresponde a la cuenta, conserva el token para volver tras iniciar sesión con la cuenta correcta', async () => {
    const usuario = userEvent.setup()
    mostrar({ [SESION]: () => Response.json(SESION_ACTIVA), [ACTIVAR]: () => problema(403, 'invitacion_no_corresponde') })

    await usuario.click(await screen.findByRole('button', { name: 'Activar perfil de personal' }))

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(window.sessionStorage.length).toBe(1)
    expect(guardado()).toContain('abc123')
  })

  it('una invitación de cuenta nueva no guarda ningún token', async () => {
    mostrar({ [CONSULTAR]: () => Response.json({ ...INVITACION, requiereSesion: false, requiereDatosPersonales: true }) })

    await screen.findByRole('heading', { name: 'Active su cuenta de personal' })

    expect(window.sessionStorage.length).toBe(0)
  })
})
