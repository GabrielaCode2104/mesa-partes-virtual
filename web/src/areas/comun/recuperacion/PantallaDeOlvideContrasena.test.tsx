import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeOlvideContrasena } from './PantallaDeOlvideContrasena'

const OLVIDE = 'POST /auth/contrasena/olvide'

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({ [OLVIDE]: () => new Response(null, { status: 202 }), ...respuestas })
  renderizar(<PantallaDeOlvideContrasena cliente={api.cliente} />, { ruta: '/olvide-contrasena' })
  return api
}

async function enviar(correo: string) {
  const usuario = userEvent.setup()
  if (correo !== '') await usuario.type(screen.getByLabelText('Correo electrónico'), correo)
  await usuario.click(screen.getByRole('button', { name: 'Enviar enlace' }))
}

/** Pantalla 10 (FR-019): no revela si el correo está registrado y el enlace llega por correo. */
describe('PantallaDeOlvideContrasena', () => {
  it('tiene un encabezado, un campo con etiqueta y la salida de volver a iniciar sesión', () => {
    mostrar()

    expect(screen.getByRole('heading', { name: 'Recupere su contraseña' })).toBeInTheDocument()
    expect(screen.getByLabelText('Correo electrónico')).toHaveAttribute('type', 'email')
    expect(screen.getByLabelText('Correo electrónico')).toHaveAttribute('autocomplete', 'email')
    expect(screen.getByRole('link', { name: 'Volver a iniciar sesión' })).toHaveAttribute('href', '/ingresar')
  })

  it('valida el correo antes de llamar a la API', async () => {
    const api = mostrar()

    await enviar('no-es-un-correo')

    expect(await screen.findByText('Escriba un correo electrónico válido.')).toBeInTheDocument()
    expect(screen.getByLabelText('Correo electrónico')).toHaveAttribute('aria-invalid', 'true')
    expect(api.total()).toBe(0)
  })

  it('exige escribir el correo', async () => {
    const api = mostrar()

    await enviar('')

    expect(await screen.findByText('Escriba un correo electrónico válido.')).toBeInTheDocument()
    expect(api.total()).toBe(0)
  })

  it('envía el correo en el cuerpo y muestra la misma confirmación sin decir si existe', async () => {
    const api = mostrar()

    await enviar('  rosa.quispe@ejemplo.pe ')

    const estado = await screen.findByRole('status')
    expect(estado).toHaveTextContent('Si el correo está registrado, le enviamos un enlace')
    expect(estado).toHaveTextContent('30 minutos')
    expect(estado).not.toHaveTextContent(/no existe|no está registrado|no encontramos/i)
    expect(await api.cuerpoDe(OLVIDE)).toEqual({ correo: 'rosa.quispe@ejemplo.pe' })
    expect(screen.getByRole('link', { name: 'Volver a iniciar sesión' })).toBeInTheDocument()
  })

  it('tras enviar ya no muestra el formulario y no repite el envío', async () => {
    const api = mostrar()

    await enviar('rosa.quispe@ejemplo.pe')
    await screen.findByRole('status')

    expect(screen.queryByLabelText('Correo electrónico')).toBeNull()
    expect(api.veces(OLVIDE)).toBe(1)
  })

  it('con un error de la API explica qué hacer y no muestra la confirmación', async () => {
    mostrar({ [OLVIDE]: () => problema(429, 'demasiadas_solicitudes') })

    await enviar('rosa.quispe@ejemplo.pe')

    expect(await screen.findByRole('alert')).toHaveTextContent('Hizo demasiados intentos. Espere un momento e inténtelo de nuevo.')
    expect(screen.queryByRole('status')).toBeNull()
    expect(screen.getByLabelText('Correo electrónico')).toBeInTheDocument()
  })

  it('mientras envía, el botón queda ocupado para evitar envíos dobles', async () => {
    mostrar({ [OLVIDE]: () => new Promise<Response>(() => undefined) })

    await enviar('rosa.quispe@ejemplo.pe')

    const boton = await screen.findByRole('button', { name: 'Enviar enlace' })
    expect(boton).toBeDisabled()
    expect(boton).toHaveAttribute('aria-busy', 'true')
  })
})
