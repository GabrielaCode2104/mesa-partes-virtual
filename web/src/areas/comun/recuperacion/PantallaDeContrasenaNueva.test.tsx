import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeContrasenaNueva } from './PantallaDeContrasenaNueva'

const RESTABLECER = 'POST /auth/contrasena/restablecer'
const FRASE = 'una frase larga y segura 2027'

beforeEach(() => {
  window.history.replaceState(null, '', '/restablecer-contrasena#token=token-de-prueba-1234567890')
})

afterEach(() => {
  window.history.replaceState(null, '', '/')
})

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}, estricto = false) {
  const api = simularApi({ [RESTABLECER]: () => new Response(null, { status: 204 }), ...respuestas })
  renderizar(<PantallaDeContrasenaNueva cliente={api.cliente} />, { ruta: '/restablecer-contrasena', estricto })
  return api
}

async function guardar(contrasena = FRASE, repetida = contrasena) {
  const usuario = userEvent.setup()
  if (contrasena !== '') await usuario.type(screen.getByLabelText('Contraseña nueva'), contrasena)
  if (repetida !== '') await usuario.type(screen.getByLabelText('Repita la contraseña nueva'), repetida)
  await usuario.click(screen.getByRole('button', { name: 'Guardar contraseña nueva' }))
}

/** Pantalla 20 (FR-019): crea la contraseña nueva con el enlace del correo; el token viaja solo en el cuerpo. */
describe('PantallaDeContrasenaNueva', () => {
  it('muestra las reglas y el aviso de que se cerrarán las sesiones abiertas', () => {
    mostrar()

    expect(screen.getByRole('heading', { name: 'Cree su contraseña nueva' })).toBeInTheDocument()
    expect(screen.getByText(/De 12 a 128 caracteres/)).toBeInTheDocument()
    expect(screen.getByText(/se cerrarán todas sus sesiones abiertas/i)).toBeInTheDocument()
    expect(screen.getByLabelText('Contraseña nueva')).toHaveAttribute('type', 'password')
    expect(screen.getByLabelText('Contraseña nueva')).toHaveAttribute('autocomplete', 'new-password')
  })

  it('lee el token del fragmento, lo borra de la dirección y lo envía solo en el cuerpo', async () => {
    const api = mostrar()

    await guardar()

    expect(await screen.findByRole('heading', { name: 'Contraseña actualizada' })).toBeInTheDocument()
    expect(await api.cuerpoDe(RESTABLECER)).toEqual({ token: 'token-de-prueba-1234567890', contrasenaNueva: FRASE })
    expect(window.location.hash).toBe('')
    expect(api.solicitudDe(RESTABLECER).url).not.toContain('token-de-prueba')
  })

  it('con el modo estricto de React conserva el token', async () => {
    const api = mostrar({}, true)

    await guardar()

    expect(await screen.findByRole('heading', { name: 'Contraseña actualizada' })).toBeInTheDocument()
    expect(await api.cuerpoDe(RESTABLECER)).toMatchObject({ token: 'token-de-prueba-1234567890' })
  })

  it('al terminar lleva a iniciar sesión y no deja ningún dato en pantalla', async () => {
    mostrar()

    await guardar()

    expect(await screen.findByRole('link', { name: 'Iniciar sesión' })).toHaveAttribute('href', '/ingresar')
    expect(screen.queryByLabelText('Contraseña nueva')).toBeNull()
  })

  it('valida la longitud y que ambas contraseñas coincidan antes de llamar a la API', async () => {
    const api = mostrar()

    await guardar('corta', 'otra')

    expect(await screen.findByText('La contraseña debe tener al menos 12 caracteres.')).toBeInTheDocument()
    expect(screen.getByText('Las contraseñas no coinciden.')).toBeInTheDocument()
    expect(api.total()).toBe(0)
  })

  it('con una contraseña insegura explica qué hacer y deja reintentar con el mismo enlace', async () => {
    const api = mostrar({ [RESTABLECER]: () => problema(422, 'contrasena_insegura') })

    await guardar()

    expect(await screen.findByRole('alert')).toHaveTextContent('La contraseña es muy común o débil. Use una más larga y difícil de adivinar.')
    expect(screen.getByLabelText('Contraseña nueva')).toBeInTheDocument()
    expect(screen.queryByText(/El enlace no es válido/)).toBeNull()
    expect(api.veces(RESTABLECER)).toBe(1)
  })

  it('con un enlace vencido o ya usado ofrece solicitar uno nuevo', async () => {
    mostrar({ [RESTABLECER]: () => problema(422, 'token_invalido') })

    await guardar()

    expect(await screen.findByRole('heading', { name: 'El enlace ya no sirve' })).toBeInTheDocument()
    expect(screen.getByText('El enlace no es válido o ya venció. Solicite uno nuevo.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Solicitar un enlace nuevo' })).toHaveAttribute('href', '/olvide-contrasena')
  })

  it('sin token en la dirección no muestra el formulario y ofrece solicitar un enlace', () => {
    window.history.replaceState(null, '', '/restablecer-contrasena')

    mostrar()

    expect(screen.getByRole('heading', { name: 'El enlace ya no sirve' })).toBeInTheDocument()
    expect(screen.queryByLabelText('Contraseña nueva')).toBeNull()
    expect(screen.getByRole('link', { name: 'Solicitar un enlace nuevo' })).toBeInTheDocument()
  })

  it('con un error de red muestra el mensaje y conserva el formulario para reintentar', async () => {
    mostrar({ [RESTABLECER]: () => problema(429, 'demasiadas_solicitudes') })

    await guardar()

    expect(await screen.findByRole('alert')).toHaveTextContent('Hizo demasiados intentos.')
    expect(screen.getByLabelText('Contraseña nueva')).toBeInTheDocument()
  })
})
