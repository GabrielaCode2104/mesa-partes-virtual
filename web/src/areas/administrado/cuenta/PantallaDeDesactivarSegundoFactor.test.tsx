import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { components } from '../../../api/esquema'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeDesactivarSegundoFactor } from './PantallaDeDesactivarSegundoFactor'

type Cuenta = components['schemas']['Cuenta']

const OBTENER = 'GET /cuenta'
const DESACTIVAR = 'DELETE /cuenta/segundo-factor'
const CONTRASENA = 'frase actual de prueba 2026'

const CUENTA: Cuenta = {
  dniEnmascarado: '****8912',
  nombres: 'María Elena Quispe Huamán',
  correoEnmascarado: 'm********@gmail.com',
  celularEnmascarado: '*** *** 321',
  correoVerificado: true,
  celularVerificado: true,
  segundoFactorActivo: true,
  segundoFactorObligatorio: false,
  roles: ['administrado'],
}

function mostrar(cuenta: Cuenta = CUENTA, respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [OBTENER]: () => Response.json(cuenta),
    [DESACTIVAR]: () => new Response(null, { status: 204 }),
    ...respuestas,
  })
  renderizar(<PantallaDeDesactivarSegundoFactor cliente={api.cliente} />, { ruta: '/cuenta/desactivar-segundo-factor' })
  return api
}

async function desactivar(opciones: { contrasena?: string; codigo?: string } = {}) {
  const usuario = userEvent.setup()
  const { contrasena = CONTRASENA, codigo = '482913' } = opciones
  const campoDeContrasena = await screen.findByLabelText('Contraseña actual')
  if (contrasena !== '') await usuario.type(campoDeContrasena, contrasena)
  if (codigo !== '') await usuario.type(screen.getByLabelText('Código de la aplicación autenticadora'), codigo)
  await usuario.click(screen.getByRole('button', { name: 'Desactivar verificación en dos pasos' }))
}

/** Pantalla 32 (T157, FR-021, P074): el administrado desactiva su segundo factor con su contraseña y un código. */
describe('PantallaDeDesactivarSegundoFactor', () => {
  it('explica qué pasa al desactivar y pide la contraseña actual y el código', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { name: 'Desactivar verificación en dos pasos' })).toBeInTheDocument()
    expect(await screen.findByLabelText('Contraseña actual')).toHaveAttribute('autocomplete', 'current-password')
    expect(screen.getByText(/protegida solo por la contraseña/i)).toBeInTheDocument()
    expect(screen.getByText(/aviso a su correo/i)).toBeInTheDocument()
    expect(screen.getByLabelText('Código de la aplicación autenticadora')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Cancelar' })).toHaveAttribute('href', '/cuenta')
  })

  it('envía la contraseña actual y el código sin espacios y confirma con el aviso por correo', async () => {
    const api = mostrar()

    await desactivar({ codigo: '482 913' })

    const estado = await screen.findByRole('status')
    expect(estado).toHaveTextContent('Verificación en dos pasos desactivada')
    expect(estado).toHaveTextContent('aviso a su correo')
    expect(await api.cuerpoDe(DESACTIVAR)).toEqual({ contrasenaActual: CONTRASENA, codigo: '482913' })
    expect(screen.getByRole('link', { name: 'Volver a Mi cuenta' })).toHaveAttribute('href', '/cuenta')
    expect(screen.queryByLabelText('Contraseña actual')).toBeNull()
  })

  it('valida la contraseña y el código antes de llamar a la API', async () => {
    const api = mostrar()

    await desactivar({ contrasena: '', codigo: '12' })

    expect(await screen.findByText('Escriba su contraseña actual.')).toBeInTheDocument()
    expect(screen.getByText('El código debe tener 6 dígitos.')).toBeInTheDocument()
    expect(api.veces(DESACTIVAR)).toBe(0)
  })

  it('con la contraseña incorrecta lo dice en ese campo y la verificación sigue activa', async () => {
    mostrar(CUENTA, { [DESACTIVAR]: () => problema(422, 'credenciales_invalidas') })

    await desactivar()

    expect(await screen.findByLabelText('Contraseña actual')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByText('La contraseña actual no es correcta. Revísela e inténtelo de nuevo.')).toBeInTheDocument()
    expect(screen.queryByRole('status')).toBeNull()
  })

  it('con un código incorrecto lo dice en el campo del código', async () => {
    mostrar(CUENTA, { [DESACTIVAR]: () => problema(422, 'codigo_invalido') })

    await desactivar()

    expect(await screen.findByLabelText('Código de la aplicación autenticadora')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByText('El código no es correcto. Revíselo e inténtelo de nuevo.')).toBeInTheDocument()
  })

  it('con otro error muestra el aviso con qué hacer y conserva el formulario', async () => {
    mostrar(CUENTA, { [DESACTIVAR]: () => problema(429, 'demasiadas_solicitudes') })

    await desactivar()

    expect(await screen.findByRole('alert')).toHaveTextContent('Hizo demasiados intentos.')
    expect(screen.getByLabelText('Contraseña actual')).toBeInTheDocument()
  })

  it('mientras envía, el botón queda ocupado para evitar envíos dobles', async () => {
    mostrar(CUENTA, { [DESACTIVAR]: () => new Promise<Response>(() => undefined) })

    await desactivar()

    const boton = await screen.findByRole('button', { name: 'Desactivar verificación en dos pasos' })
    expect(boton).toBeDisabled()
    expect(boton).toHaveAttribute('aria-busy', 'true')
  })

  it('si el segundo factor es obligatorio (personal) no ofrece el formulario y lo explica', async () => {
    const api = mostrar({ ...CUENTA, segundoFactorObligatorio: true, roles: ['mesa_partes'] })

    expect(await screen.findByText(/obligatoria para su cuenta/i)).toBeInTheDocument()
    expect(screen.queryByLabelText('Contraseña actual')).toBeNull()
    expect(screen.queryByRole('button', { name: 'Desactivar verificación en dos pasos' })).toBeNull()
    expect(screen.getByRole('link', { name: 'Volver a Mi cuenta' })).toHaveAttribute('href', '/cuenta')
    expect(api.veces(DESACTIVAR)).toBe(0)
  })

  it('si ya está desactivada lo dice y no ofrece el formulario', async () => {
    mostrar({ ...CUENTA, segundoFactorActivo: false })

    expect(await screen.findByText(/ya está desactivada en su cuenta/i)).toBeInTheDocument()
    expect(screen.queryByLabelText('Contraseña actual')).toBeNull()
  })

  it('sin sesión lleva a iniciar sesión', async () => {
    mostrar(CUENTA, { [OBTENER]: () => problema(401, 'no_autenticado') })

    expect(await screen.findByText('/ingresar')).toBeInTheDocument()
  })
})
