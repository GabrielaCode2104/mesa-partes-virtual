import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { components } from '../../../api/esquema'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeRegistro } from './PantallaDeRegistro'

type SesionActual = components['schemas']['SesionActual']

const TEXTOS = 'GET /textos-legales'
const INICIAR = 'POST /registro'
const VALIDAR = 'POST /registro/validar-datos'
const SESION = 'GET /auth/sesion'
const CERRAR = 'POST /auth/cerrar-sesion'
const REGISTRO = '3fa85f64-5717-4562-b3fc-2c963f66afa6'
const VERIFICAR = `POST /registro/${REGISTRO}/verificar`
const REENVIAR = `POST /registro/${REGISTRO}/reenviar`

const TERMINOS = { id: '11111111-1111-4111-8111-111111111111', tipo: 'terminos_notificacion', version: 1, titulo: 'Términos de notificación electrónica', contenido: 'Contenido de los términos.' }
const DATOS = { id: '22222222-2222-4222-8222-222222222222', tipo: 'datos_personales', version: 1, titulo: 'Tratamiento de datos personales', contenido: 'Contenido de la política.' }
const DECLARACION = { id: '33333333-3333-4333-8333-333333333333', tipo: 'declaracion_jurada', version: 1, titulo: 'Declaración jurada', contenido: 'Contenido de la declaración.' }

const INICIADO = { registroId: REGISTRO, correoEnmascarado: 'm••••@gmail.com', reenviarEnSegundos: 45 }
const CELULAR = 'Celular de contacto (opcional)'
const CODIGO = 'Código del correo'

afterEach(() => {
  vi.useRealTimers()
})

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [SESION]: () => problema(401, 'no_autenticado'),
    [TEXTOS]: () => Response.json([TERMINOS, DATOS, DECLARACION]),
    [VALIDAR]: () => new Response(null, { status: 204 }),
    [INICIAR]: () => Response.json(INICIADO, { status: 202 }),
    ...respuestas,
  })
  renderizar(<PantallaDeRegistro cliente={api.cliente} />, { ruta: '/registro' })
  return api
}

/** Espera a que la pantalla compruebe que no hay sesión y muestre el formulario del paso 1. */
async function esperarFormulario() {
  await screen.findByRole('heading', { level: 1, name: 'Abra su casilla electrónica' })
}

async function llenarDatos(usuario: ReturnType<typeof userEvent.setup>, celular = '987654321') {
  await usuario.type(await screen.findByLabelText('DNI'), '45879123')
  await usuario.type(screen.getByLabelText('Nombres y apellidos'), 'María Elena Quispe Huamán')
  await usuario.type(screen.getByLabelText('Correo electrónico'), 'maria.quispe@gmail.com')
  if (celular !== '') {
    await usuario.type(screen.getByLabelText(CELULAR), celular)
  }
  await usuario.click(screen.getByRole('button', { name: 'Continuar' }))
}

async function aceptarYElegirContrasena(usuario: ReturnType<typeof userEvent.setup>, contrasena = 'cuaderno verde 2026') {
  await usuario.click(await screen.findByLabelText(/Acepto recibir notificaciones/))
  await usuario.click(screen.getByLabelText(/Autorizo el tratamiento de mis datos personales/))
  await usuario.click(screen.getByLabelText(/Declaro bajo juramento/))
  await usuario.type(screen.getByLabelText('Cree una contraseña'), contrasena)
  await usuario.type(screen.getByLabelText('Repita la contraseña'), contrasena)
  await usuario.click(screen.getByRole('button', { name: 'Enviar código de verificación' }))
}

async function hastaLosCodigos(usuario: ReturnType<typeof userEvent.setup>) {
  await llenarDatos(usuario)
  await aceptarYElegirContrasena(usuario)
  await screen.findByRole('heading', { name: 'Confirme que el correo es suyo' })
}

describe('PantallaDeRegistro: paso 1, sus datos (pantalla 1)', () => {
  it('pide DNI, nombres, correo y un celular de contacto opcional con su etiqueta y ofrece iniciar sesión', async () => {
    mostrar()
    await esperarFormulario()

    expect(screen.getByRole('heading', { level: 1, name: 'Abra su casilla electrónica' })).toBeInTheDocument()
    expect(screen.getByText('PASO 1 DE 3 · SUS DATOS')).toBeInTheDocument()
    expect(screen.getByLabelText('DNI')).toHaveAttribute('inputmode', 'numeric')
    expect(screen.getByLabelText('Nombres y apellidos')).toBeInTheDocument()
    expect(screen.getByLabelText('Correo electrónico')).toHaveAttribute('type', 'email')
    expect(screen.getByLabelText(CELULAR)).toHaveAttribute('inputmode', 'numeric')
    expect(screen.getByText('La institución podrá usarlo para comunicarse sobre su trámite.')).toBeInTheDocument()
    expect(screen.queryByText(/recibirá un código/)).toBeNull()
    expect(screen.getByRole('link', { name: 'Ya tengo cuenta · Iniciar sesión' })).toHaveAttribute('href', '/ingresar')
  })

  it('sin celular de contacto los datos son válidos y el cuerpo no lleva celular (enmienda 30)', async () => {
    const api = mostrar()

    await llenarDatos(userEvent.setup(), '')

    expect(await screen.findByText('PASO 2 DE 3 · ACEPTACIONES')).toBeInTheDocument()
    expect(await api.cuerpoDe(VALIDAR)).toEqual({ dni: '45879123', nombres: 'María Elena Quispe Huamán', correo: 'maria.quispe@gmail.com' })
  })

  it('sin celular de contacto el registro tampoco lo envía', async () => {
    const api = mostrar()
    const usuario = userEvent.setup()

    await llenarDatos(usuario, '')
    await aceptarYElegirContrasena(usuario)

    await screen.findByRole('heading', { name: 'Confirme que el correo es suyo' })
    expect(await api.cuerpoDe(INICIAR)).not.toHaveProperty('celular')
  })

  it('valida el formato antes de pasar al paso siguiente y no llama a la API', async () => {
    const api = mostrar()
    const usuario = userEvent.setup()
    await esperarFormulario()

    await usuario.type(screen.getByLabelText('DNI'), '4587')
    await usuario.type(screen.getByLabelText('Nombres y apellidos'), 'Al')
    await usuario.type(screen.getByLabelText('Correo electrónico'), 'sin-arroba')
    await usuario.type(screen.getByLabelText(CELULAR), '812345678')
    await usuario.click(screen.getByRole('button', { name: 'Continuar' }))

    expect(await screen.findByText('El DNI debe tener 8 dígitos.')).toBeInTheDocument()
    expect(screen.getByText('Escriba sus nombres y apellidos (al menos 3 caracteres).')).toBeInTheDocument()
    expect(screen.getByText('Escriba un correo electrónico válido.')).toBeInTheDocument()
    expect(screen.getByText('El celular debe tener 9 dígitos y empezar con 9.')).toBeInTheDocument()
    expect(api.veces(VALIDAR)).toBe(0)
    expect(api.veces(INICIAR)).toBe(0)
  })

  it('con datos válidos comprueba el DNI y el correo, pasa al paso 2 y no envía el registro todavía (FR-049)', async () => {
    const api = mostrar()

    await llenarDatos(userEvent.setup())

    expect(await screen.findByText('PASO 2 DE 3 · ACEPTACIONES')).toBeInTheDocument()
    expect(api.veces(VALIDAR)).toBe(1)
    expect(await api.cuerpoDe(VALIDAR)).toEqual({
      dni: '45879123',
      nombres: 'María Elena Quispe Huamán',
      correo: 'maria.quispe@gmail.com',
      celular: '987654321',
    })
    expect(api.veces(INICIAR)).toBe(0)
  })

  it('el campo DNI declara autocomplete="username" para los gestores de contraseñas (RNF-15)', async () => {
    mostrar()
    expect(await screen.findByLabelText('DNI')).toHaveAttribute('autocomplete', 'username')
  })

  it('mientras comprueba si hay una sesión abierta no muestra el formulario', () => {
    mostrar({ [SESION]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveTextContent('Comprobando su sesión')
    expect(screen.queryByLabelText('DNI')).toBeNull()
  })

  it('con una sesión abierta no deja iniciar un registro nuevo: avisa y lleva a la casilla o permite cerrarla (FR-050)', async () => {
    const api = mostrar({ [SESION]: () => Response.json({ estado: 'activa', roles: ['administrado'], tieneCasilla: true }), [CERRAR]: () => new Response(null, { status: 204 }) })
    const usuario = userEvent.setup()

    expect(await screen.findByRole('heading', { name: 'Ya tiene una sesión abierta' })).toBeInTheDocument()
    expect(screen.getByRole('note')).toHaveTextContent('primero debe cerrar la sesión actual')
    expect(screen.queryByLabelText('DNI')).toBeNull()
    expect(screen.getByRole('link', { name: 'Ir a mi casilla' })).toHaveAttribute('href', '/casilla')

    await usuario.click(screen.getByRole('button', { name: 'Cerrar sesión' }))

    expect(api.veces(CERRAR)).toBe(1)
    expect(api.veces(VALIDAR)).toBe(0)
  })

  it('con una sesión que falta completar (segundo factor) lleva a continuarla en lugar de registrar', async () => {
    mostrar({ [SESION]: () => Response.json({ estado: 'pendiente_segundo_factor', roles: ['administrado'] }) })

    expect(await screen.findByRole('link', { name: 'Continuar con mi sesión' })).toHaveAttribute('href', '/ingresar/verificacion')
    expect(screen.queryByLabelText('DNI')).toBeNull()
  })

  it('si la sesión no se puede comprobar por un fallo de red muestra el formulario', async () => {
    mostrar({ [SESION]: () => problema(500, 'desconocido') })

    expect(await screen.findByLabelText('DNI')).toBeInTheDocument()
  })

  it('un DNI que ya tiene casilla se informa en el paso 1, sin pasar al paso 2, con las dos salidas (FR-049)', async () => {
    mostrar({ [VALIDAR]: () => problema(409, 'dni_ya_registrado') })
    const usuario = userEvent.setup()

    await llenarDatos(usuario)

    const aviso = await screen.findByRole('alert')
    expect(aviso).toHaveTextContent(
      'Ya existe una casilla con este DNI en esta institución. Si es suya, inicie sesión o recupere su contraseña. Si usted no la creó, comuníquese con la institución.',
    )
    expect(within(aviso).getByRole('link', { name: 'Iniciar sesión' })).toHaveAttribute('href', '/ingresar')
    // T115 implementó la pantalla de recuperar la contraseña: la segunda salida ya es un enlace.
    expect(within(aviso).getByRole('link', { name: 'Olvidé mi contraseña' })).toHaveAttribute('href', '/olvide-contrasena')
    expect(screen.getByText('PASO 1 DE 3 · SUS DATOS')).toBeInTheDocument()
    expect(screen.getByLabelText('DNI')).toHaveValue('45879123')
  })

  it('el mensaje de error recibe el foco para que se perciba (RNF-16)', async () => {
    mostrar({ [VALIDAR]: () => problema(409, 'dni_ya_registrado') })

    await llenarDatos(userEvent.setup())

    expect(await screen.findByRole('alert')).toHaveFocus()
  })

  it('un correo que usa otra cuenta se informa en el paso 1 y pide otro correo', async () => {
    mostrar({ [VALIDAR]: () => problema(409, 'correo_no_disponible') })

    await llenarDatos(userEvent.setup())

    expect(await screen.findByRole('alert')).toHaveTextContent('Ese correo electrónico no está disponible. Use otro correo e inténtelo de nuevo.')
    expect(screen.getByText('PASO 1 DE 3 · SUS DATOS')).toBeInTheDocument()
  })

  it('con demasiados intentos informa que espere y no avanza', async () => {
    mostrar({ [VALIDAR]: () => problema(429, 'demasiadas_solicitudes') })

    await llenarDatos(userEvent.setup())

    expect(await screen.findByRole('alert')).toHaveTextContent('Hizo demasiados intentos. Espere un momento e inténtelo de nuevo.')
    expect(screen.getByText('PASO 1 DE 3 · SUS DATOS')).toBeInTheDocument()
  })

  it('mientras comprueba los datos el botón queda ocupado', async () => {
    mostrar({ [VALIDAR]: () => new Promise<Response>(() => undefined) })
    const usuario = userEvent.setup()

    await llenarDatos(usuario)

    expect(screen.getByRole('button', { name: 'Continuar' })).toBeDisabled()
  })
})

describe('PantallaDeRegistro: paso 2, aceptaciones y contraseña (pantalla 2)', () => {
  it('muestra las tres aceptaciones separadas y los dos campos de contraseña con botón de mostrar (RNF-15)', async () => {
    mostrar()
    await llenarDatos(userEvent.setup())

    expect(await screen.findByRole('heading', { name: 'Lea y acepte antes de continuar' })).toBeInTheDocument()
    expect(screen.getByLabelText(/Acepto recibir notificaciones/)).not.toBeChecked()
    // Enmienda 30: las alertas van a su correo; el texto ya no promete alertas al celular.
    expect(screen.getByLabelText(/Acepto recibir notificaciones/).closest('label')).toHaveTextContent(
      'Acepto recibir notificaciones en mi casilla electrónica, con alertas a mi correo, conforme a la Ley 31736.',
    )
    expect(screen.getByText('Enviaremos un código a su correo.')).toBeInTheDocument()
    expect(screen.getByLabelText(/Autorizo el tratamiento de mis datos personales/)).not.toBeChecked()
    expect(screen.getByLabelText(/Declaro bajo juramento/)).not.toBeChecked()
    expect(screen.getByLabelText('Cree una contraseña')).toHaveAttribute('type', 'password')
    expect(screen.getByLabelText('Repita la contraseña')).toHaveAttribute('autocomplete', 'new-password')
    expect(screen.getAllByRole('button', { name: 'Mostrar contraseña' })).toHaveLength(2)
  })

  it('«Leer términos» abre un diálogo con el texto vigente que entregó la API', async () => {
    mostrar()
    const usuario = userEvent.setup()
    await llenarDatos(usuario)

    await usuario.click(await screen.findByRole('button', { name: 'Leer términos' }))

    const dialogo = screen.getByRole('dialog', { name: 'Términos de notificación electrónica' })
    expect(dialogo).toHaveTextContent('Contenido de los términos.')
  })

  it('sin marcar cada aceptación indica cuál falta y no envía nada', async () => {
    const api = mostrar()
    const usuario = userEvent.setup()
    await llenarDatos(usuario)
    await usuario.click(await screen.findByLabelText(/Acepto recibir notificaciones/))
    await usuario.type(screen.getByLabelText('Cree una contraseña'), 'cuaderno verde 2026')
    await usuario.type(screen.getByLabelText('Repita la contraseña'), 'cuaderno verde 2026')

    await usuario.click(screen.getByRole('button', { name: 'Enviar código de verificación' }))

    expect(await screen.findByText('Debe aceptar el tratamiento de sus datos personales para continuar.')).toBeInTheDocument()
    expect(screen.getByText('Debe marcar la declaración jurada para continuar.')).toBeInTheDocument()
    expect(api.veces(INICIAR)).toBe(0)
  })

  it('valida la longitud y la coincidencia de la contraseña', async () => {
    const api = mostrar()
    const usuario = userEvent.setup()
    await llenarDatos(usuario)
    await usuario.click(await screen.findByLabelText(/Acepto recibir notificaciones/))
    await usuario.click(screen.getByLabelText(/Autorizo el tratamiento de mis datos personales/))
    await usuario.click(screen.getByLabelText(/Declaro bajo juramento/))
    await usuario.type(screen.getByLabelText('Cree una contraseña'), 'corta')
    await usuario.type(screen.getByLabelText('Repita la contraseña'), 'otra')

    await usuario.click(screen.getByRole('button', { name: 'Enviar código de verificación' }))

    expect(await screen.findByText('La contraseña debe tener al menos 12 caracteres.')).toBeInTheDocument()
    expect(screen.getByText('Las contraseñas no coinciden.')).toBeInTheDocument()
    expect(api.veces(INICIAR)).toBe(0)
  })

  it('envía los datos con las versiones vigentes de los tres textos y pasa al código', async () => {
    const api = mostrar()

    await hastaLosCodigos(userEvent.setup())

    expect(await api.cuerpoDe(INICIAR)).toEqual({
      dni: '45879123',
      nombres: 'María Elena Quispe Huamán',
      correo: 'maria.quispe@gmail.com',
      celular: '987654321',
      contrasena: 'cuaderno verde 2026',
      aceptaciones: { terminosNotificacionId: TERMINOS.id, datosPersonalesId: DATOS.id, declaracionJuradaId: DECLARACION.id },
    })
  })

  it.each([
    // Los dos primeros solo ocurren aquí si alguien se registró entre el paso 1 y el 2 (FR-010).
    ['dni_ya_registrado', 409, 'Ya existe una casilla con este DNI en esta institución.'],
    ['correo_no_disponible', 409, 'Ese correo electrónico no está disponible.'],
    ['contrasena_insegura', 422, 'La contraseña es muy común o débil. Use una más larga y difícil de adivinar.'],
    ['aceptacion_requerida', 422, 'Falta marcar una o más declaraciones. Márquelas todas para continuar.'],
  ])('muestra el error %s de la API sin pasar al código', async (codigo, estado, mensaje) => {
    mostrar({ [INICIAR]: () => problema(estado, codigo) })
    const usuario = userEvent.setup()
    await llenarDatos(usuario)

    await aceptarYElegirContrasena(usuario)

    expect(await screen.findByRole('alert')).toHaveTextContent(mensaje)
    expect(screen.queryByRole('heading', { name: 'Confirme que el correo es suyo' })).toBeNull()
  })

  it('con un DNI ya registrado ofrece iniciar sesión', async () => {
    mostrar({ [INICIAR]: () => problema(409, 'dni_ya_registrado') })
    const usuario = userEvent.setup()
    await llenarDatos(usuario)
    await aceptarYElegirContrasena(usuario)

    const aviso = await screen.findByRole('alert')

    expect(within(aviso).getByRole('link', { name: 'Iniciar sesión' })).toHaveAttribute('href', '/ingresar')
  })

  it('«Volver» regresa al paso 1 conservando lo escrito', async () => {
    mostrar()
    const usuario = userEvent.setup()
    await llenarDatos(usuario)

    await usuario.click(await screen.findByRole('button', { name: 'Volver al paso anterior' }))

    expect(screen.getByLabelText('DNI')).toHaveValue('45879123')
  })
})

describe('PantallaDeRegistro: paso 3, verificación (pantalla 3)', () => {
  it('pide un solo código, el del correo, con el correo enmascarado y sin nada del celular (enmienda 30)', async () => {
    mostrar()

    await hastaLosCodigos(userEvent.setup())

    expect(screen.getByText('PASO 3 DE 3 · VERIFICACIÓN')).toBeInTheDocument()
    expect(screen.getByText('Le enviamos un código de 6 dígitos a m••••@gmail.com. Vence en 10 minutos.')).toBeInTheDocument()
    expect(screen.getByLabelText(CODIGO)).toHaveAttribute('autocomplete', 'one-time-code')
    expect(screen.getByLabelText(CODIGO)).toHaveAttribute('inputmode', 'numeric')
    expect(screen.getAllByRole('textbox')).toHaveLength(1)
    expect(screen.queryByText(/celular|SMS/i)).toBeNull()
    expect(screen.queryByRole('button', { name: /celular/i })).toBeNull()
    expect(screen.getByRole('button', { name: 'Verificar y abrir mi casilla' })).toBeInTheDocument()
  })

  it('envía solo el código del correo y lleva a la casilla', async () => {
    const api = mostrar({ [VERIFICAR]: () => Response.json({ estado: 'activa', roles: ['administrado'] } satisfies SesionActual, { status: 201 }) })
    const usuario = userEvent.setup()
    await hastaLosCodigos(usuario)

    await usuario.type(screen.getByLabelText(CODIGO), '482 915')
    await usuario.click(screen.getByRole('button', { name: 'Verificar y abrir mi casilla' }))

    expect(await screen.findByTestId('ruta')).toHaveTextContent('/casilla')
    expect(await api.cuerpoDe(VERIFICAR)).toEqual({ codigoCorreo: '482915' })
  })

  it('valida que el código tenga 6 dígitos', async () => {
    const api = mostrar()
    const usuario = userEvent.setup()
    await hastaLosCodigos(usuario)

    await usuario.type(screen.getByLabelText(CODIGO), '123')
    await usuario.click(screen.getByRole('button', { name: 'Verificar y abrir mi casilla' }))

    expect(await screen.findAllByText('El código debe tener 6 dígitos.')).toHaveLength(1)
    expect(api.veces(VERIFICAR)).toBe(0)
  })

  it.each([
    ['codigo_invalido', 'El código no es correcto. Revíselo e inténtelo de nuevo.'],
    ['codigo_vencido', 'El código venció. Solicite uno nuevo.'],
    ['intentos_agotados', 'Superó el número de intentos. Solicite un código nuevo.'],
  ])('un código con error %s se informa sin repetir los datos', async (codigo, mensaje) => {
    mostrar({ [VERIFICAR]: () => problema(422, codigo) })
    const usuario = userEvent.setup()
    await hastaLosCodigos(usuario)
    await usuario.type(screen.getByLabelText(CODIGO), '111111')

    await usuario.click(screen.getByRole('button', { name: 'Verificar y abrir mi casilla' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(mensaje)
    expect(screen.getByLabelText(CODIGO)).toBeInTheDocument()
  })

  it('el reenvío va solo al correo, espera la cuenta regresiva y no repite los datos', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const api = mostrar({ [REENVIAR]: () => Response.json({ reenviarEnSegundos: 45 }, { status: 202 }) })
    const usuario = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    await hastaLosCodigos(usuario)

    const porCorreo = screen.getByRole('button', { name: 'Reenviar el código' })
    expect(porCorreo).toBeDisabled()
    expect(screen.getByText('¿No le llegó?')).toBeInTheDocument()
    expect(screen.getByText(/Podrá reenviar el código en 45 segundos/)).toBeInTheDocument()

    await vi.advanceTimersByTimeAsync(45_000)
    expect(porCorreo).toBeEnabled()
    expect(screen.getByText('Ya puede pedir el código de nuevo.')).toBeInTheDocument()
    await usuario.click(porCorreo)

    expect(await screen.findByText(/Podrá reenviar el código en/)).toBeInTheDocument()
    expect(await api.cuerpoDe(REENVIAR)).toEqual({ canal: 'correo' })
    expect(api.veces(REENVIAR)).toBe(1)
    expect(api.veces(INICIAR)).toBe(1)
  })

  it('mientras verifica el botón queda ocupado', async () => {
    mostrar({ [VERIFICAR]: () => new Promise<Response>(() => undefined) })
    const usuario = userEvent.setup()
    await hastaLosCodigos(usuario)
    await usuario.type(screen.getByLabelText(CODIGO), '111111')

    await usuario.click(screen.getByRole('button', { name: 'Verificar y abrir mi casilla' }))

    expect(await screen.findByRole('button', { name: 'Verificar y abrir mi casilla' })).toHaveAttribute('aria-busy', 'true')
  })
})
