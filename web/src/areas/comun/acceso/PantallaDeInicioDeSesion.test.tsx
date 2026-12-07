import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { components } from '../../../api/esquema'
import { guardarInvitacionPendiente } from '../../../api/invitacionPendiente'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeInicioDeSesion } from './PantallaDeInicioDeSesion'

type SesionActual = components['schemas']['SesionActual']

const INICIAR = 'POST /auth/iniciar-sesion'

async function ingresar(dni: string, contrasena: string) {
  const usuario = userEvent.setup()
  if (dni !== '') await usuario.type(screen.getByLabelText('DNI'), dni)
  if (contrasena !== '') await usuario.type(screen.getByLabelText('Contraseña'), contrasena)
  await usuario.click(screen.getByRole('button', { name: 'Ingresar' }))
}

function mostrar(respuestas: Parameters<typeof simularApi>[0]) {
  const api = simularApi(respuestas)
  renderizar(<PantallaDeInicioDeSesion cliente={api.cliente} />)
  return api
}

describe('PantallaDeInicioDeSesion', () => {
  it('tiene un encabezado y campos con etiqueta', () => {
    mostrar({})

    expect(screen.getByRole('heading', { name: 'Ingresar a Mesa de Partes Virtual' })).toBeInTheDocument()
    expect(screen.getByText('Use su DNI y su contraseña.')).toBeInTheDocument()
    expect(screen.getByLabelText('DNI')).toHaveAttribute('inputmode', 'numeric')
    expect(screen.getByLabelText('Contraseña')).toHaveAttribute('type', 'password')
  })

  it('T411: en escritorio es una tarjeta angosta y centrada de 28 rem con el botón al ancho de su texto (RNF-31)', () => {
    mostrar({})

    const tarjeta = document.querySelector('[data-ancho="tarjeta"]')
    expect(tarjeta).not.toBeNull()
    expect(tarjeta).toHaveClass('lg:max-w-[28rem]', 'lg:border', 'lg:bg-pergamino')
    const boton = screen.getByRole('button', { name: 'Ingresar' })
    expect(boton).toHaveClass('lg:w-auto')
    expect(boton.parentElement).toHaveClass('lg:justify-center')
  })

  it('ofrece crear la casilla y recuperar la contraseña (T115)', () => {
    mostrar({})

    expect(screen.getByRole('link', { name: 'Olvidé mi contraseña' })).toHaveAttribute('href', '/olvide-contrasena')
    expect(screen.getByRole('link', { name: 'Crear mi casilla' })).toHaveAttribute('href', '/registro')
  })

  it('valida el DNI y la contraseña antes de llamar a la API', async () => {
    const api = mostrar({})

    await ingresar('123', '')

    expect(await screen.findByText('El DNI debe tener 8 dígitos.')).toBeInTheDocument()
    expect(screen.getByText('Escriba su contraseña.')).toBeInTheDocument()
    expect(screen.getByLabelText('DNI')).toHaveAttribute('aria-invalid', 'true')
    expect(api.total()).toBe(0)
  })

  it('envía el DNI y la contraseña y lleva a la verificación en dos pasos', async () => {
    const api = mostrar({
      [INICIAR]: () => Response.json({ estado: 'pendiente_segundo_factor', roles: ['administrado'] } satisfies SesionActual),
    })

    await ingresar('45879123', 'una frase larga y segura')

    expect(await screen.findByText('/ingresar/verificacion')).toBeInTheDocument()
    expect(await api.cuerpoDe(INICIAR)).toEqual({ dni: '45879123', contrasena: 'una frase larga y segura' })
  })

  it.each<[SesionActual, string]>([
    [{ estado: 'activa', roles: ['administrado'] }, '/casilla'],
    [{ estado: 'activa', roles: ['director'] }, '/institucion/bandeja'],
    [{ estado: 'activa', roles: ['administrador_institucion'] }, '/institucion'],
    [{ estado: 'activa', roles: ['superadministrador'] }, '/plataforma'],
    [{ estado: 'pendiente_configurar_segundo_factor', roles: ['mesa_partes'] }, '/seguridad/segundo-factor'],
  ])('con la sesión %j lleva a %s', async (sesion, destino) => {
    mostrar({ [INICIAR]: () => Response.json(sesion) })

    await ingresar('45879123', 'una frase larga y segura')

    expect(await screen.findByText(destino)).toBeInTheDocument()
  })

  it('T160: con una invitación pendiente y la sesión activa vuelve a la activación de la invitación', async () => {
    guardarInvitacionPendiente('abc123')
    mostrar({ [INICIAR]: () => Response.json({ estado: 'activa', roles: ['administrado'] }) })

    await ingresar('45879123', 'una frase larga y segura')

    expect(await screen.findByText('/invitacion')).toBeInTheDocument()
    window.sessionStorage.clear()
  })

  it.each([
    [401, 'credenciales_invalidas', 'El DNI o la contraseña no son correctos.'],
    [423, 'cuenta_bloqueada', 'Su cuenta está bloqueada por unos minutos tras varios intentos fallidos.'],
    [429, 'demasiadas_solicitudes', 'Hizo demasiados intentos. Espere un momento e inténtelo de nuevo.'],
  ])('con el error %i (%s) muestra el mensaje y no cambia de pantalla', async (estado, codigo, mensaje) => {
    mostrar({ [INICIAR]: () => problema(estado, codigo) })

    await ingresar('45879123', 'una frase larga y segura')

    expect(await screen.findByRole('alert')).toHaveTextContent(mensaje)
    expect(screen.getByTestId('ruta')).toHaveTextContent(/^\/$/)
  })

  it('no revela si el DNI existe: la misma respuesta para cualquier credencial incorrecta', async () => {
    mostrar({ [INICIAR]: () => problema(401, 'credenciales_invalidas') })

    await ingresar('11111111', 'otra contraseña cualquiera')

    expect(await screen.findByRole('alert')).not.toHaveTextContent(/no existe|no está registrado/i)
  })

  it('mientras envía, el botón queda ocupado para evitar envíos dobles', async () => {
    mostrar({ [INICIAR]: () => new Promise<Response>(() => undefined) })

    await ingresar('45879123', 'una frase larga y segura')

    const boton = await screen.findByRole('button', { name: 'Ingresar' })
    expect(boton).toBeDisabled()
    expect(boton).toHaveAttribute('aria-busy', 'true')
  })
})
