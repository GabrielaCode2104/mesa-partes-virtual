import { act, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { components } from '../../../api/esquema'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeActivacionDeInvitacion } from './PantallaDeActivacionDeInvitacion'

type Invitacion = components['schemas']['Invitacion']

const CONSULTAR = 'POST /invitaciones/consultar'
const CODIGOS = 'POST /invitaciones/codigos'
const ACTIVAR = 'POST /invitaciones/activar'

const INVITACION: Invitacion = {
  institucion: { nombre: 'I.E. Demo Los Andes', tipo: 'publica', subdominio: 'losandes', colorInstitucional: '#1F4E79' },
  rol: 'mesa_partes',
  nombres: 'Lucía Ayala Pariona',
  correoEnmascarado: 'l••••@losandes.edu.pe',
  requiereDatosPersonales: true,
  requiereSesion: false,
}
const CODIGOS_ENVIADOS = { correoEnmascarado: 'l••••@losandes.edu.pe', reenviarEnSegundos: 45 }

beforeEach(() => {
  window.history.replaceState(null, '', '/invitacion#token=abc123')
})

afterEach(() => {
  window.history.replaceState(null, '', '/')
})

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}, estricto = false) {
  const api = simularApi({
    [CONSULTAR]: () => Response.json(INVITACION),
    [CODIGOS]: () => Response.json(CODIGOS_ENVIADOS, { status: 202 }),
    ...respuestas,
  })
  renderizar(<PantallaDeActivacionDeInvitacion cliente={api.cliente} />, { ruta: '/invitacion', estricto })
  return api
}

async function pasarAlPasoDeCodigos(usuario = userEvent.setup()) {
  await usuario.type(await screen.findByLabelText('DNI'), '45879123')
  await usuario.click(screen.getByRole('button', { name: 'Enviar código de verificación' }))
  await screen.findByLabelText('Código del correo')
  return usuario
}

async function completarCodigos(usuario: ReturnType<typeof userEvent.setup>, contrasena = 'cuaderno verde 2026') {
  await usuario.type(screen.getByLabelText('Código del correo'), '482913')
  await usuario.type(screen.getByLabelText('Cree una contraseña'), contrasena)
  await usuario.type(screen.getByLabelText('Repita la contraseña'), contrasena)
}

describe('PantallaDeActivacionDeInvitacion: la invitación', () => {
  it('lee el token del fragmento, lo borra de la dirección y lo envía solo en el cuerpo', async () => {
    const api = mostrar()

    await screen.findByRole('heading', { name: 'Active su cuenta de personal' })
    expect(window.location.hash).toBe('')
    expect(await api.cuerpoDe(CONSULTAR)).toEqual({ token: 'abc123' })
    expect(api.solicitudDe(CONSULTAR).url).not.toContain('abc123')
    expect(window.localStorage.length).toBe(0)
    expect(window.sessionStorage.length).toBe(0)
  })

  it('consulta la invitación una sola vez aunque React monte la pantalla dos veces', async () => {
    const api = mostrar({}, true)

    await screen.findByRole('heading', { name: 'Active su cuenta de personal' })
    expect(api.veces(CONSULTAR)).toBe(1)
  })

  it('mientras consulta muestra un estado de espera', () => {
    mostrar({ [CONSULTAR]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveTextContent('Cargando su invitación…')
  })

  it('presenta la institución, el rol y la persona invitada con el correo enmascarado', async () => {
    mostrar()

    const datos = await screen.findByRole('region', { name: 'Datos de la invitación' })
    expect(datos).toHaveTextContent('I.E. Demo Los Andes')
    expect(datos).toHaveTextContent('Mesa de partes')
    expect(datos).toHaveTextContent('Lucía Ayala Pariona')
    expect(datos).toHaveTextContent('l••••@losandes.edu.pe')
  })

  describe('escritorio (T420, RNF-31 reglas 1 y 2)', () => {
    it('es una tarjeta angosta y centrada de 35 rem', async () => {
      mostrar()

      await screen.findByRole('region', { name: 'Datos de la invitación' })
      expect(document.querySelector('[data-ancho="formulario"]')).toHaveClass('lg:max-w-[35rem]', 'lg:bg-pergamino')
    })

    it('los datos de la invitación son una lista de etiqueta y valor con institución, rol, para y correo', async () => {
      mostrar()

      const datos = await screen.findByRole('region', { name: 'Datos de la invitación' })
      const pares = [...datos.querySelectorAll('dt')].map((etiqueta) => [etiqueta.textContent, etiqueta.nextElementSibling?.textContent])
      expect(pares).toEqual([
        ['Institución', 'I.E. Demo Los Andes'],
        ['Rol', 'Mesa de partes'],
        ['Para', 'Lucía Ayala Pariona'],
        ['Correo', 'l••••@losandes.edu.pe'],
      ])
    })

    it('«Enviar código de verificación» mide su texto en escritorio y va a la derecha', async () => {
      mostrar()

      const boton = await screen.findByRole('button', { name: 'Enviar código de verificación' })
      expect(boton).toHaveClass('lg:w-auto')
      expect(boton.parentElement).toHaveClass('lg:justify-end')
    })
  })

  it('sin token en la dirección es una invitación no válida y no llama a la API', async () => {
    window.history.replaceState(null, '', '/invitacion')
    const api = mostrar()

    expect(await screen.findByRole('heading', { name: 'Esta invitación ya no es válida' })).toBeInTheDocument()
    expect(api.total()).toBe(0)
  })

  it('una invitación inexistente, usada o vencida lo dice y orienta a pedir una nueva', async () => {
    mostrar({ [CONSULTAR]: () => problema(404, 'invitacion_invalida') })

    expect(await screen.findByRole('heading', { name: 'Esta invitación ya no es válida' })).toBeInTheDocument()
    expect(screen.getByText(/La invitación no es válida o ya venció/)).toBeInTheDocument()
  })

  it('si el correo ya tiene cuenta, pide iniciar sesión y no pide el DNI', async () => {
    mostrar({ [CONSULTAR]: () => Response.json({ ...INVITACION, requiereDatosPersonales: false, requiereSesion: true }) })

    expect(await screen.findByRole('link', { name: 'Iniciar sesión' })).toHaveAttribute('href', '/ingresar')
    expect(screen.queryByLabelText('DNI')).not.toBeInTheDocument()
  })
})

describe('PantallaDeActivacionDeInvitacion: superadministrador en el acceso de plataforma', () => {
  const DE_PLATAFORMA: Invitacion = {
    institucion: null,
    rol: 'superadministrador',
    nombres: 'Superadministrador',
    correoEnmascarado: 'a********@gmail.com',
    requiereDatosPersonales: true,
    requiereSesion: false,
  }

  function mostrarDePlataforma(respuestas: Parameters<typeof simularApi>[0] = {}) {
    return mostrar({ [CONSULTAR]: () => Response.json(DE_PLATAFORMA), ...respuestas })
  }

  async function completarFormulario(usuario: ReturnType<typeof userEvent.setup>, contrasena = 'cuaderno verde 2026') {
    await usuario.type(await screen.findByLabelText('DNI'), '70000001')
    await usuario.type(screen.getByLabelText('Cree una contraseña'), contrasena)
    await usuario.type(screen.getByLabelText('Repita la contraseña'), contrasena)
  }

  it('presenta la plataforma y el rol, sin institución', async () => {
    mostrarDePlataforma()

    expect(await screen.findByRole('heading', { name: 'Active su cuenta de superadministrador' })).toBeInTheDocument()
    const datos = screen.getByRole('region', { name: 'Datos de la invitación' })
    expect(datos).toHaveTextContent('Plataforma Mesa de Partes Virtual')
    expect(datos).toHaveTextContent('Superadministrador')
    expect(datos).toHaveTextContent('a********@gmail.com')
  })

  it('una invitación sin la propiedad institucion también es de plataforma (T398)', async () => {
    const { institucion: _omitida, ...sinInstitucion } = DE_PLATAFORMA
    mostrar({ [CONSULTAR]: () => Response.json(sinInstitucion) })

    expect(await screen.findByRole('heading', { name: 'Active su cuenta de superadministrador' })).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Datos de la invitación' })).toHaveTextContent('Plataforma Mesa de Partes Virtual')
  })

  it('pide DNI y contraseña en un solo paso, sin celular ni códigos de verificación (enmienda 30)', async () => {
    const api = mostrarDePlataforma()

    await screen.findByLabelText('DNI')
    expect(screen.queryByLabelText(/Celular/)).not.toBeInTheDocument()
    expect(screen.queryByText(/celular|SMS/i)).not.toBeInTheDocument()
    expect(screen.getByLabelText('Cree una contraseña')).toHaveAttribute('type', 'password')
    expect(screen.getByLabelText('Repita la contraseña')).toBeInTheDocument()
    expect(screen.queryByLabelText('Código del correo')).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Código del celular')).not.toBeInTheDocument()
    expect(api.veces(CODIGOS)).toBe(0)
  })

  it('avisa que el segundo factor es obligatorio y se configura a continuación', async () => {
    mostrarDePlataforma()

    expect(await screen.findByText(/verificación en dos pasos, obligatoria/)).toBeInTheDocument()
  })

  it('valida el DNI y la contraseña antes de llamar a la API', async () => {
    const api = mostrarDePlataforma()
    const usuario = userEvent.setup()

    await usuario.type(await screen.findByLabelText('DNI'), '123')
    await usuario.type(screen.getByLabelText('Cree una contraseña'), 'corta')
    await usuario.type(screen.getByLabelText('Repita la contraseña'), 'otra')
    await usuario.click(screen.getByRole('button', { name: 'Activar mi cuenta' }))

    expect(await screen.findByText('El DNI debe tener 8 dígitos.')).toBeInTheDocument()
    expect(screen.getByText('La contraseña debe tener al menos 12 caracteres.')).toBeInTheDocument()
    expect(screen.getByText('Las contraseñas no coinciden.')).toBeInTheDocument()
    expect(api.veces(ACTIVAR)).toBe(0)
  })

  it('activa con el token, el DNI y la contraseña, sin celular, y lleva a configurar el segundo factor', async () => {
    const api = mostrarDePlataforma({
      [ACTIVAR]: () => Response.json({ estado: 'pendiente_configurar_segundo_factor', roles: ['superadministrador'] }, { status: 201 }),
    })
    const usuario = userEvent.setup()

    await completarFormulario(usuario)
    await usuario.click(screen.getByRole('button', { name: 'Activar mi cuenta' }))

    expect(await screen.findByText('/seguridad/segundo-factor')).toBeInTheDocument()
    expect(await api.cuerpoDe(ACTIVAR)).toEqual({ token: 'abc123', dni: '70000001', contrasena: 'cuaderno verde 2026' })
    expect(api.veces(CODIGOS)).toBe(0)
  })

  it('muestra el error de la API y permite corregir', async () => {
    mostrarDePlataforma({ [ACTIVAR]: () => problema(422, 'contrasena_insegura') })
    const usuario = userEvent.setup()

    await completarFormulario(usuario)
    await usuario.click(screen.getByRole('button', { name: 'Activar mi cuenta' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('La contraseña es muy común o débil.')
    expect(screen.getByRole('button', { name: 'Activar mi cuenta' })).toBeEnabled()
  })
})

describe('PantallaDeActivacionDeInvitacion: paso 1, el DNI', () => {
  it('pide solo el DNI y promete un código a su correo, sin celular (enmienda 30)', async () => {
    mostrar()

    await screen.findByLabelText('DNI')
    expect(screen.queryByLabelText(/Celular/)).not.toBeInTheDocument()
    expect(screen.getByText('Enviaremos un código a su correo. Su DNI solo lo conoce la institución.')).toBeInTheDocument()
    expect(screen.queryByText(/celular|SMS/i)).not.toBeInTheDocument()
  })

  it('valida el DNI antes de llamar a la API', async () => {
    const api = mostrar()
    const usuario = userEvent.setup()

    await usuario.type(await screen.findByLabelText('DNI'), '123')
    await usuario.click(screen.getByRole('button', { name: 'Enviar código de verificación' }))

    expect(await screen.findByText('El DNI debe tener 8 dígitos.')).toBeInTheDocument()
    expect(api.veces(CODIGOS)).toBe(0)
  })

  it('envía solo el token y el DNI y pasa al paso del código', async () => {
    const api = mostrar()

    await pasarAlPasoDeCodigos()

    expect(await api.cuerpoDe(CODIGOS)).toEqual({ token: 'abc123', dni: '45879123' })
    expect(screen.getByText('Enviamos un código de 6 dígitos a l••••@losandes.edu.pe. Vence en 10 minutos.')).toBeInTheDocument()
  })

  it('un DNI ya registrado se informa sin exponer datos y orienta a iniciar sesión o recuperar la contraseña', async () => {
    mostrar({ [CODIGOS]: () => problema(409, 'dni_ya_registrado') })
    const usuario = userEvent.setup()

    await usuario.type(await screen.findByLabelText('DNI'), '45879123')
    await usuario.click(screen.getByRole('button', { name: 'Enviar código de verificación' }))

    const aviso = await screen.findByRole('alert')
    expect(aviso).toHaveTextContent('Este DNI ya tiene una cuenta en esta institución. Inicie sesión con ella para activar su invitación')
    expect(screen.getByRole('link', { name: 'Iniciar sesión' })).toHaveAttribute('href', '/ingresar')
    // Desde T115 existe la pantalla de recuperar la contraseña, así que el enlace ya se muestra.
    expect(screen.getByRole('link', { name: 'Recuperar mi contraseña' })).toHaveAttribute('href', '/olvide-contrasena')
  })

  it('mientras envía el código el botón queda ocupado', async () => {
    mostrar({ [CODIGOS]: () => new Promise<Response>(() => undefined) })
    const usuario = userEvent.setup()

    await usuario.type(await screen.findByLabelText('DNI'), '45879123')
    await usuario.click(screen.getByRole('button', { name: 'Enviar código de verificación' }))

    expect(await screen.findByRole('button', { name: 'Enviar código de verificación' })).toHaveAttribute('aria-busy', 'true')
  })
})

describe('PantallaDeActivacionDeInvitacion: paso 2, el código del correo y la contraseña', () => {
  it('todos los campos tienen etiqueta, hay un solo código y se indican las reglas de la contraseña', async () => {
    mostrar()
    await pasarAlPasoDeCodigos()

    expect(screen.getByLabelText('Código del correo')).toHaveAttribute('inputmode', 'numeric')
    expect(screen.queryByLabelText(/Código del celular/)).not.toBeInTheDocument()
    expect(screen.queryByText(/celular|SMS/i)).not.toBeInTheDocument()
    expect(screen.getByLabelText('Cree una contraseña')).toHaveAttribute('type', 'password')
    expect(screen.getByText(/Entre 12 y 128 caracteres/)).toBeInTheDocument()
    expect(screen.getByText(/obligatoria para el personal/)).toBeInTheDocument()
  })

  it('valida el código, el largo de la contraseña y que coincida', async () => {
    const api = mostrar()
    const usuario = await pasarAlPasoDeCodigos()

    await usuario.type(screen.getByLabelText('Código del correo'), '12')
    await usuario.type(screen.getByLabelText('Cree una contraseña'), 'corta')
    await usuario.type(screen.getByLabelText('Repita la contraseña'), 'otra')
    await usuario.click(screen.getByRole('button', { name: 'Activar mi cuenta' }))

    expect(await screen.findAllByText('El código debe tener 6 dígitos.')).toHaveLength(1)
    expect(screen.getByText('La contraseña debe tener al menos 12 caracteres.')).toBeInTheDocument()
    expect(screen.getByText('Las contraseñas no coinciden.')).toBeInTheDocument()
    expect(api.veces(ACTIVAR)).toBe(0)
  })

  it('activa la cuenta con el token, el DNI, la contraseña y el código del correo, sin celular, y lleva al segundo factor', async () => {
    const api = mostrar({
      [ACTIVAR]: () => Response.json({ estado: 'pendiente_configurar_segundo_factor', roles: ['mesa_partes'] }, { status: 201 }),
    })
    const usuario = await pasarAlPasoDeCodigos()

    await completarCodigos(usuario)
    await usuario.click(screen.getByRole('button', { name: 'Activar mi cuenta' }))

    expect(await screen.findByText('/seguridad/segundo-factor')).toBeInTheDocument()
    expect(await api.cuerpoDe(ACTIVAR)).toEqual({
      token: 'abc123',
      dni: '45879123',
      contrasena: 'cuaderno verde 2026',
      codigoCorreo: '482913',
    })
  })

  it.each([
    ['codigo_invalido', 'El código no es correcto. Revíselo e inténtelo de nuevo.'],
    ['codigo_vencido', 'El código venció. Solicite uno nuevo.'],
    ['intentos_agotados', 'Superó el número de intentos. Solicite un código nuevo.'],
    ['contrasena_insegura', 'La contraseña es muy común o débil. Use una más larga y difícil de adivinar.'],
  ])('con el error %s muestra el mensaje y permite corregir', async (codigo, mensaje) => {
    mostrar({ [ACTIVAR]: () => problema(422, codigo) })
    const usuario = await pasarAlPasoDeCodigos()

    await completarCodigos(usuario)
    await usuario.click(screen.getByRole('button', { name: 'Activar mi cuenta' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(mensaje)
    expect(screen.getByRole('button', { name: 'Activar mi cuenta' })).toBeEnabled()
  })

  it('si la invitación se invalida durante la activación, muestra la pantalla de invitación no válida', async () => {
    mostrar({ [ACTIVAR]: () => problema(404, 'invitacion_invalida') })
    const usuario = await pasarAlPasoDeCodigos()

    await completarCodigos(usuario)
    await usuario.click(screen.getByRole('button', { name: 'Activar mi cuenta' }))

    expect(await screen.findByRole('heading', { name: 'Esta invitación ya no es válida' })).toBeInTheDocument()
  })

  it('permite volver a corregir el DNI sin perder lo escrito', async () => {
    mostrar()
    const usuario = await pasarAlPasoDeCodigos()

    await usuario.click(screen.getByRole('button', { name: 'Cambiar DNI' }))

    expect(screen.getByLabelText('DNI')).toHaveValue('45879123')
  })

  describe('reenvío del código', () => {
    beforeEach(() => {
      vi.useFakeTimers({ shouldAdvanceTime: true })
    })
    afterEach(() => {
      vi.useRealTimers()
    })

    it('se habilita al terminar la espera y envía los mismos datos de nuevo', async () => {
      const api = mostrar()
      const usuario = await pasarAlPasoDeCodigos(userEvent.setup({ advanceTimers: vi.advanceTimersByTime }))
      const reenviar = screen.getByRole('button', { name: 'Reenviar el código' })

      expect(reenviar).toBeDisabled()
      expect(screen.getByText('Podrá reenviar el código en 45 segundos.')).toBeInTheDocument()

      await act(async () => {
        await vi.advanceTimersByTimeAsync(45_000)
      })
      expect(reenviar).toBeEnabled()

      await usuario.click(reenviar)
      expect(await screen.findByText('Podrá reenviar el código en 45 segundos.')).toBeInTheDocument()
      expect(api.veces(CODIGOS)).toBe(2)
      expect(await api.cuerpoDe(CODIGOS, 1)).toEqual({ token: 'abc123', dni: '45879123' })
    })
  })
})
