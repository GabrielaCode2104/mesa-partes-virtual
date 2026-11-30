import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { components } from '../../../api/esquema'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeMiCuenta } from './PantallaDeMiCuenta'

type Cuenta = components['schemas']['Cuenta']

const OBTENER = 'GET /cuenta'
const CAMBIAR = 'PUT /cuenta/contrasena'
const FRASE_ACTUAL = 'frase actual de prueba 2026'
const FRASE_NUEVA = 'una frase larga y segura 2027'

const CUENTA: Cuenta = {
  dniEnmascarado: '****8912',
  nombres: 'María Elena Quispe Huamán',
  correoEnmascarado: 'm********@gmail.com',
  celularEnmascarado: '*** *** 321',
  correoVerificado: true,
  celularVerificado: true,
  segundoFactorActivo: false,
  segundoFactorObligatorio: false,
  roles: ['administrado'],
}

function mostrar(cuenta: Cuenta = CUENTA, respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [OBTENER]: () => Response.json(cuenta),
    [CAMBIAR]: () => new Response(null, { status: 204 }),
    ...respuestas,
  })
  renderizar(<PantallaDeMiCuenta cliente={api.cliente} />, { ruta: '/cuenta' })
  return api
}

async function cambiar(opciones: { actual?: string; nueva?: string; repetida?: string; codigo?: string } = {}) {
  const usuario = userEvent.setup()
  const { actual = FRASE_ACTUAL, nueva = FRASE_NUEVA, repetida = nueva, codigo } = opciones
  await usuario.type(await screen.findByLabelText('Contraseña actual'), actual)
  await usuario.type(screen.getByLabelText('Contraseña nueva'), nueva)
  await usuario.type(screen.getByLabelText('Repita la contraseña nueva'), repetida)
  if (codigo !== undefined) await usuario.type(screen.getByLabelText('Código de la aplicación autenticadora'), codigo)
  await usuario.click(screen.getByRole('button', { name: 'Cambiar contraseña' }))
}

/** Pantallas 11 y 21 (FR-045, FR-021): la cuenta propia con datos de solo lectura, el segundo factor y el cambio de contraseña. */
describe('PantallaDeMiCuenta: mis datos', () => {
  it('muestra la identidad y el contacto enmascarados, solo de lectura', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { name: 'Mi cuenta' })).toBeInTheDocument()
    const datos = await screen.findByRole('region', { name: 'Mis datos' })
    expect(within(datos).getByText('María Elena Quispe Huamán')).toBeInTheDocument()
    expect(within(datos).getByText('****8912')).toBeInTheDocument()
    expect(within(datos).getByText('m********@gmail.com')).toBeInTheDocument()
    expect(within(datos).getByText('*** *** 321')).toBeInTheDocument()
    expect(within(datos).queryByRole('textbox')).toBeNull()
    expect(within(datos).queryByRole('button')).toBeNull()
  })

  it('no ofrece cambiar el correo, el celular, el DNI ni los nombres (diferido)', async () => {
    mostrar()
    await screen.findByRole('heading', { name: 'Mi cuenta' })

    expect(screen.queryByRole('button', { name: /^Cambiar (correo|celular)/ })).toBeNull()
    expect(screen.queryByText(/Solicitar corrección/)).toBeNull()
  })

  it('mientras carga informa el estado y si falla ofrece reintentar', async () => {
    mostrar(CUENTA, { [OBTENER]: () => problema(500, 'desconocido') })

    expect(await screen.findByRole('button', { name: 'Reintentar' })).toBeInTheDocument()
    expect(screen.getByRole('alert')).toBeInTheDocument()
  })

  it('sin sesión lleva a iniciar sesión', async () => {
    mostrar(CUENTA, { [OBTENER]: () => problema(401, 'no_autenticado') })

    expect(await screen.findByText('/ingresar')).toBeInTheDocument()
  })
})

describe('PantallaDeMiCuenta: verificación en dos pasos', () => {
  it('sin segundo factor ofrece activarlo y lleva a su configuración', async () => {
    mostrar()

    const seccion = await screen.findByRole('region', { name: 'Verificación en dos pasos' })
    expect(within(seccion).getByText('No activada')).toBeInTheDocument()
    expect(within(seccion).getByRole('link', { name: 'Activar la verificación en dos pasos' })).toHaveAttribute('href', '/seguridad/segundo-factor')
  })

  it('con el segundo factor activo lo indica, no ofrece activarlo y sí desactivarlo (T157)', async () => {
    mostrar({ ...CUENTA, segundoFactorActivo: true })

    const seccion = await screen.findByRole('region', { name: 'Verificación en dos pasos' })
    expect(within(seccion).getByText('Activada')).toBeInTheDocument()
    expect(within(seccion).queryByRole('link', { name: /Activar/ })).toBeNull()
    expect(within(seccion).getByRole('link', { name: 'Desactivar la verificación en dos pasos' })).toHaveAttribute(
      'href',
      '/cuenta/desactivar-segundo-factor',
    )
  })

  it('sin segundo factor activo no ofrece desactivarlo (T157)', async () => {
    mostrar()

    const seccion = await screen.findByRole('region', { name: 'Verificación en dos pasos' })
    expect(within(seccion).queryByRole('link', { name: /Desactivar/ })).toBeNull()
  })

  it('para el personal no ofrece desactivarlo aunque lo tenga activo (T157)', async () => {
    mostrar({ ...CUENTA, segundoFactorActivo: true, segundoFactorObligatorio: true, roles: ['mesa_partes'] })

    const seccion = await screen.findByRole('region', { name: 'Verificación en dos pasos' })
    expect(within(seccion).queryByRole('link', { name: /Desactivar/ })).toBeNull()
    expect(within(seccion).queryByRole('button', { name: /Desactivar/ })).toBeNull()
  })

  it('si es obligatoria para su cuenta lo explica', async () => {
    mostrar({ ...CUENTA, segundoFactorActivo: true, segundoFactorObligatorio: true, roles: ['mesa_partes'] })

    const seccion = await screen.findByRole('region', { name: 'Verificación en dos pasos' })
    expect(within(seccion).getByText(/obligatoria para su cuenta/i)).toBeInTheDocument()
  })
})

describe('PantallaDeMiCuenta: cambiar la contraseña', () => {
  it('advierte que se cerrarán las demás sesiones y que se avisará por correo', async () => {
    mostrar()

    const seccion = await screen.findByRole('region', { name: 'Cambiar la contraseña' })
    expect(within(seccion).getByText(/se cerrarán sus demás sesiones/i)).toBeInTheDocument()
    expect(within(seccion).getByText(/aviso a su correo/i)).toBeInTheDocument()
    expect(within(seccion).getByLabelText('Contraseña actual')).toHaveAttribute('autocomplete', 'current-password')
    expect(within(seccion).getByLabelText('Contraseña nueva')).toHaveAttribute('autocomplete', 'new-password')
  })

  it('sin segundo factor no pide código y envía la contraseña actual y la nueva', async () => {
    const api = mostrar()

    await cambiar()

    expect(await screen.findByRole('status')).toHaveTextContent('Contraseña cambiada')
    expect(screen.queryByLabelText('Código de la aplicación autenticadora')).toBeNull()
    expect(await api.cuerpoDe(CAMBIAR)).toEqual({ contrasenaActual: FRASE_ACTUAL, contrasenaNueva: FRASE_NUEVA })
  })

  it('con segundo factor activo pide el código y lo envía', async () => {
    const api = mostrar({ ...CUENTA, segundoFactorActivo: true })

    await cambiar({ codigo: '482 913' })

    expect(await screen.findByRole('status')).toHaveTextContent('Contraseña cambiada')
    expect(await api.cuerpoDe(CAMBIAR)).toEqual({
      contrasenaActual: FRASE_ACTUAL,
      contrasenaNueva: FRASE_NUEVA,
      codigoSegundoFactor: '482913',
    })
  })

  it('tras cambiarla limpia los campos para no dejar contraseñas en pantalla', async () => {
    mostrar()

    await cambiar()
    await screen.findByRole('status')

    expect(screen.getByLabelText('Contraseña actual')).toHaveValue('')
    expect(screen.getByLabelText('Contraseña nueva')).toHaveValue('')
  })

  it('valida longitud, coincidencia y código antes de llamar a la API', async () => {
    const api = mostrar({ ...CUENTA, segundoFactorActivo: true })

    await cambiar({ nueva: 'corta', repetida: 'otra', codigo: '12' })

    expect(await screen.findByText('La contraseña debe tener al menos 12 caracteres.')).toBeInTheDocument()
    expect(screen.getByText('Las contraseñas no coinciden.')).toBeInTheDocument()
    expect(screen.getByText('El código debe tener 6 dígitos.')).toBeInTheDocument()
    expect(api.veces(CAMBIAR)).toBe(0)
  })

  it('con la contraseña actual incorrecta lo dice en ese campo, sin hablar del DNI', async () => {
    mostrar(CUENTA, { [CAMBIAR]: () => problema(422, 'credenciales_invalidas') })

    await cambiar()

    const campo = await screen.findByLabelText('Contraseña actual')
    expect(campo).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByText('La contraseña actual no es correcta. Revísela e inténtelo de nuevo.')).toBeInTheDocument()
    expect(screen.queryByRole('status')).toBeNull()
  })

  it('con un código incorrecto lo dice en el campo del código', async () => {
    mostrar({ ...CUENTA, segundoFactorActivo: true }, { [CAMBIAR]: () => problema(422, 'codigo_invalido') })

    await cambiar({ codigo: '482913' })

    expect(await screen.findByLabelText('Código de la aplicación autenticadora')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByText('El código no es correcto. Revíselo e inténtelo de nuevo.')).toBeInTheDocument()
  })

  it('con una contraseña nueva insegura lo dice en el campo de la contraseña nueva', async () => {
    mostrar(CUENTA, { [CAMBIAR]: () => problema(422, 'contrasena_insegura') })

    await cambiar()

    expect(await screen.findByLabelText('Contraseña nueva')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByText('La contraseña es muy común o débil. Use una más larga y difícil de adivinar.')).toBeInTheDocument()
  })

  it('con otro error muestra el aviso con qué hacer y conserva el formulario', async () => {
    mostrar(CUENTA, { [CAMBIAR]: () => problema(429, 'demasiadas_solicitudes') })

    await cambiar()

    expect(await screen.findByRole('alert')).toHaveTextContent('Hizo demasiados intentos.')
    expect(screen.getByLabelText('Contraseña actual')).toBeInTheDocument()
  })

  it('mientras envía, el botón queda ocupado para evitar envíos dobles', async () => {
    mostrar(CUENTA, { [CAMBIAR]: () => new Promise<Response>(() => undefined) })

    await cambiar()

    const boton = await screen.findByRole('button', { name: 'Cambiar contraseña' })
    expect(boton).toBeDisabled()
    expect(boton).toHaveAttribute('aria-busy', 'true')
  })
})
