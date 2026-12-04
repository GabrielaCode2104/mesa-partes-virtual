import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDePagosEnLinea } from './PantallaDePagosEnLinea'

const OBTENER = 'GET /admin/pagos/credenciales'
const GUARDAR = 'PUT /admin/pagos/credenciales'
const URL_DE_NOTIFICACION = 'https://los-andes.mesadepartesvirtual.win/api/pagos/notificaciones/mercadopago'
const SIN_CONFIGURAR = { configuradas: false, modo: 'prueba', urlDeNotificacion: URL_DE_NOTIFICACION }
const CONFIGURADAS = { configuradas: true, modo: 'prueba', tokenFin: '4f2a', verificadasEn: '2026-12-01T15:00:00Z', urlDeNotificacion: URL_DE_NOTIFICACION }
const TOKEN = 'APP_USR-1234567890-token-de-prueba-4f2a'
const SECRETO = 'secreto-del-webhook-9c1d'

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [OBTENER]: () => Response.json(SIN_CONFIGURAR),
    [GUARDAR]: () => Response.json(CONFIGURADAS),
    ...respuestas,
  })
  renderizar(<PantallaDePagosEnLinea cliente={api.cliente} />, { ruta: '/institucion/pagos' })
  return api
}

async function escribirCredenciales() {
  const usuario = userEvent.setup()
  await usuario.type(await screen.findByLabelText('Token de acceso'), TOKEN)
  await usuario.type(screen.getByLabelText('Secreto del webhook'), SECRETO)
  return usuario
}

afterEach(() => {
  localStorage.clear()
  sessionStorage.clear()
})

/** Pantalla 51, parte de credenciales (T266, FR-223, FR-224, RNF-15, RNF-16, RNF-27). */
describe('PantallaDePagosEnLinea (pantalla 51)', () => {
  it('sin credenciales avisa que no se puede cobrar y muestra la dirección de notificación', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { level: 1, name: 'Pagos en línea' })).toBeInTheDocument()
    expect(screen.getByText(/Mientras no configure las credenciales/)).toBeInTheDocument()
    expect(screen.getByText(URL_DE_NOTIFICACION)).toBeInTheDocument()
    expect(screen.getByText(/nunca recibe ni guarda datos de tarjeta/)).toBeInTheDocument()
    expect(screen.getByRole('checkbox', { name: /Son credenciales de prueba/ })).toBeChecked()
  })

  it('con credenciales muestra solo el final del token, nunca el valor', async () => {
    mostrar({ [OBTENER]: () => Response.json(CONFIGURADAS) })

    expect(await screen.findByText('Pago en línea habilitado')).toBeInTheDocument()
    expect(screen.getByText(/El token termina en ····4f2a/)).toBeInTheDocument()
    expect(screen.getByLabelText('Token de acceso')).toHaveValue('')
    expect(screen.getByLabelText('Secreto del webhook')).toHaveValue('')
  })

  it('los dos campos usan CampoDeContrasena: ocultos y con mostrar u ocultar independiente por campo', async () => {
    const usuario = userEvent.setup()
    mostrar()

    const token = await screen.findByLabelText('Token de acceso')
    const secreto = screen.getByLabelText('Secreto del webhook')
    expect(token).toHaveAttribute('type', 'password')
    expect(secreto).toHaveAttribute('type', 'password')

    const [mostrarToken] = screen.getAllByRole('button', { name: 'Mostrar credencial' })
    await usuario.click(mostrarToken!)

    expect(token).toHaveAttribute('type', 'text')
    expect(secreto).toHaveAttribute('type', 'password')
    expect(screen.getByRole('button', { name: 'Ocultar credencial' })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.queryByRole('button', { name: /contraseña/ })).toBeNull()
  })

  it('los campos no ofrecen contraseñas guardadas del navegador: new-password y nombres propios (T383, FR-290)', async () => {
    mostrar()

    const token = await screen.findByLabelText('Token de acceso')
    const secreto = screen.getByLabelText('Secreto del webhook')
    expect(token).toHaveAttribute('autocomplete', 'new-password')
    expect(secreto).toHaveAttribute('autocomplete', 'new-password')
    expect(token).toHaveAttribute('name', 'mercado-pago-token-de-acceso')
    expect(secreto).toHaveAttribute('name', 'mercado-pago-secreto-del-webhook')
  })

  it('después de guardar los dos campos vuelven a ocultos con el ícono del ojo abierto (T383, FR-290)', async () => {
    mostrar()
    const usuario = await escribirCredenciales()
    for (const boton of screen.getAllByRole('button', { name: 'Mostrar credencial' })) {
      await usuario.click(boton)
    }
    expect(screen.getByLabelText('Token de acceso')).toHaveAttribute('type', 'text')

    await usuario.click(screen.getByRole('button', { name: 'Guardar y comprobar' }))
    await screen.findByText(/Las credenciales se guardaron cifradas/)

    expect(screen.getByLabelText('Token de acceso')).toHaveAttribute('type', 'password')
    expect(screen.getByLabelText('Secreto del webhook')).toHaveAttribute('type', 'password')
    const botones = screen.getAllByRole('button', { name: 'Mostrar credencial' })
    expect(botones).toHaveLength(2)
    for (const boton of botones) {
      expect(boton).toHaveAttribute('aria-pressed', 'false')
      // El ojo abierto (con su pupila) indica que el valor está oculto; el ojo tachado no tiene círculo.
      expect(boton.querySelector('svg circle')).not.toBeNull()
    }
  })

  it('guarda y comprueba con el modo de prueba, se queda en la pantalla con el mensaje y limpia los campos', async () => {
    const api = mostrar()
    const usuario = await escribirCredenciales()

    await usuario.click(screen.getByRole('button', { name: 'Guardar y comprobar' }))

    expect(await screen.findByText(/Las credenciales se guardaron cifradas y la conexión con Mercado Pago funciona/)).toBeInTheDocument()
    expect(await api.cuerpoDe(GUARDAR)).toEqual({ accessToken: TOKEN, webhookSecret: SECRETO, modo: 'prueba' })
    expect(screen.getByLabelText('Token de acceso')).toHaveValue('')
    expect(screen.getByLabelText('Secreto del webhook')).toHaveValue('')
    expect(document.body).not.toHaveTextContent(TOKEN)
  })

  it('sin la casilla de prueba guarda en modo de producción', async () => {
    const api = mostrar()
    const usuario = await escribirCredenciales()

    await usuario.click(screen.getByRole('checkbox', { name: /Son credenciales de prueba/ }))
    await usuario.click(screen.getByRole('button', { name: 'Guardar y comprobar' }))

    await waitFor(() => expect(api.veces(GUARDAR)).toBe(1))
    expect(await api.cuerpoDe(GUARDAR)).toMatchObject({ modo: 'produccion' })
  })

  it('no guarda nada en el almacenamiento del navegador ni en la dirección', async () => {
    mostrar()
    const usuario = await escribirCredenciales()

    await usuario.click(screen.getByRole('button', { name: 'Guardar y comprobar' }))
    await screen.findByText(/Las credenciales se guardaron cifradas/)

    expect(localStorage.length).toBe(0)
    expect(sessionStorage.length).toBe(0)
    expect(screen.getByTestId('ruta')).toHaveTextContent('/institucion/pagos')
    expect(screen.getByTestId('ruta')).not.toHaveTextContent(/token|secreto|APP_USR/i)
  })

  it('con los campos vacíos avisa en cada campo y no envía', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.click(await screen.findByRole('button', { name: 'Guardar y comprobar' }))

    expect(await screen.findByText('Pegue el token de acceso.')).toBeInTheDocument()
    expect(screen.getByText('Pegue el secreto del webhook.')).toBeInTheDocument()
    expect(screen.getByLabelText('Token de acceso')).toHaveFocus()
    expect(api.veces(GUARDAR)).toBe(0)
  })

  it('si Mercado Pago no reconoce las credenciales avisa con el foco, no guarda y conserva lo escrito', async () => {
    mostrar({ [GUARDAR]: () => problema(422, 'credenciales_pago_invalidas') })
    const usuario = await escribirCredenciales()

    await usuario.click(screen.getByRole('button', { name: 'Guardar y comprobar' }))

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('No se pudo conectar con Mercado Pago')
    expect(alerta).toHaveTextContent('No se guardó nada')
    expect(alerta).toHaveFocus()
    expect(screen.getByLabelText('Token de acceso')).toHaveValue(TOKEN)
    expect(screen.getByLabelText('Secreto del webhook')).toHaveValue(SECRETO)
  })

  it('si Mercado Pago no responde lo dice con el mensaje de la pasarela', async () => {
    mostrar({ [GUARDAR]: () => problema(503, 'pasarela_no_disponible') })
    const usuario = await escribirCredenciales()

    await usuario.click(screen.getByRole('button', { name: 'Guardar y comprobar' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('No pudimos comunicarnos con Mercado Pago')
  })
})
