import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { components } from '../../../api/esquema'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeVerificacion } from './PantallaDeVerificacion'

type SesionActual = components['schemas']['SesionActual']

const VERIFICAR = 'POST /auth/segundo-factor'
const RECUPERACION = 'POST /auth/segundo-factor/recuperacion'

function mostrar(respuestas: Parameters<typeof simularApi>[0]) {
  const api = simularApi(respuestas)
  renderizar(<PantallaDeVerificacion cliente={api.cliente} />)
  return api
}

describe('PantallaDeVerificacion', () => {
  it('pide el código de 6 dígitos de la aplicación con su etiqueta', () => {
    mostrar({})

    expect(screen.getByRole('heading', { name: 'Verificación en dos pasos' })).toBeInTheDocument()
    expect(screen.getByLabelText('Código de la aplicación')).toHaveAttribute('inputmode', 'numeric')
    expect(screen.getByRole('button', { name: 'Confirmar' })).toBeInTheDocument()
  })

  it('envía el código sin espacios y, con la sesión activa, lleva a la casilla', async () => {
    const api = mostrar({
      [VERIFICAR]: () => Response.json({ estado: 'activa', roles: ['administrado'] } satisfies SesionActual),
    })
    const usuario = userEvent.setup()

    await usuario.type(screen.getByLabelText('Código de la aplicación'), '731 204')
    await usuario.click(screen.getByRole('button', { name: 'Confirmar' }))

    expect(await screen.findByText('/casilla')).toBeInTheDocument()
    expect(await api.cuerpoDe(VERIFICAR)).toEqual({ codigo: '731204' })
  })

  it('rechaza un código que no tiene 6 dígitos sin llamar a la API', async () => {
    const api = mostrar({})
    const usuario = userEvent.setup()

    await usuario.type(screen.getByLabelText('Código de la aplicación'), 'abc')
    await usuario.click(screen.getByRole('button', { name: 'Confirmar' }))

    expect(await screen.findByText('El código debe tener 6 dígitos.')).toBeInTheDocument()
    expect(api.total()).toBe(0)
  })

  it('muestra el mensaje cuando el código no es correcto', async () => {
    mostrar({ [VERIFICAR]: () => problema(401, 'codigo_invalido') })
    const usuario = userEvent.setup()

    await usuario.type(screen.getByLabelText('Código de la aplicación'), '000000')
    await usuario.click(screen.getByRole('button', { name: 'Confirmar' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('El código no es correcto. Revíselo e inténtelo de nuevo.')
    expect(screen.getByTestId('ruta')).toHaveTextContent(/^\/$/)
  })

  it('permite usar un código de recuperación y lleva a configurar el segundo factor de nuevo', async () => {
    const api = mostrar({
      [RECUPERACION]: () =>
        Response.json({ estado: 'pendiente_configurar_segundo_factor', roles: ['mesa_partes'] } satisfies SesionActual),
    })
    const usuario = userEvent.setup()

    await usuario.click(screen.getByRole('button', { name: 'Usar un código de recuperación' }))
    await usuario.type(screen.getByLabelText('Código de recuperación'), 'k7qm-2xpa-h5td-3wvn')
    await usuario.click(screen.getByRole('button', { name: 'Confirmar' }))

    expect(await screen.findByText('/seguridad/segundo-factor')).toBeInTheDocument()
    expect(await api.cuerpoDe(RECUPERACION)).toEqual({ codigoRecuperacion: 'K7QM2XPAH5TD3WVN' })
  })

  it('permite volver al código de la aplicación desde el de recuperación', async () => {
    mostrar({})
    const usuario = userEvent.setup()

    await usuario.click(screen.getByRole('button', { name: 'Usar un código de recuperación' }))
    await usuario.click(screen.getByRole('button', { name: 'Usar el código de la aplicación' }))

    expect(screen.getByLabelText('Código de la aplicación')).toBeInTheDocument()
  })

  it('la pérdida del segundo factor se resuelve pidiendo el restablecimiento a la institución (FR-023)', async () => {
    mostrar({})
    const usuario = userEvent.setup()

    expect(screen.queryByText(/Perdí mi aplicación y mis códigos/)).not.toBeInTheDocument()
    expect(screen.queryByText(/24 horas/)).not.toBeInTheDocument()

    const resumen = screen.getByText('Solicite el restablecimiento a su institución')
    expect(screen.getByText(/administración de su institución restablezca/)).not.toBeVisible()
    await usuario.click(resumen)
    expect(screen.getByText(/administración de su institución restablezca/)).toBeVisible()
  })
})
