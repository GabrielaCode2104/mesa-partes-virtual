import { fireEvent, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mensajeParaCodigo } from '../../../api/errores'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { ErrorDeAjusteDeLogotipo, ajustarLogotipo } from './ajusteDeLogotipo'
import { PantallaDeRegistroDeInstitucion } from './PantallaDeRegistroDeInstitucion'

// jsdom no tiene `canvas`: el ajuste se prueba en ajusteDeLogotipo.test.ts; aquí se comprueba cómo lo usa la pantalla (T468).
vi.mock('./ajusteDeLogotipo', async (original) => ({
  ...(await original<typeof import('./ajusteDeLogotipo')>()),
  ajustarLogotipo: vi.fn(async () => ({
    archivo: new File([new Uint8Array([9, 9, 9])], 'logotipo.png', { type: 'image/png' }),
    tipo: 'image/png',
    ancho: 512,
    alto: 512,
  })),
}))

const crearDireccion = vi.fn(() => 'blob:vista-ajustada')
const liberarDireccion = vi.fn()

beforeEach(() => {
  crearDireccion.mockClear()
  liberarDireccion.mockClear()
  vi.mocked(ajustarLogotipo).mockClear()
  Object.defineProperty(URL, 'createObjectURL', { value: crearDireccion, configurable: true, writable: true })
  Object.defineProperty(URL, 'revokeObjectURL', { value: liberarDireccion, configurable: true, writable: true })
})

afterEach(() => {
  Reflect.deleteProperty(URL, 'createObjectURL')
  Reflect.deleteProperty(URL, 'revokeObjectURL')
})

const ID = '3fa85f64-5717-4562-b3fc-2c963f66afa6'
const REGISTRAR = 'POST /plataforma/instituciones'
const DISPONIBILIDAD = 'GET /plataforma/subdominios/disponibilidad'
const LOGOTIPO = `PUT /plataforma/instituciones/${ID}/logotipo`

const REGISTRADA = {
  id: ID,
  nombre: 'I.E. Demo Los Andes',
  tipo: 'publica',
  subdominio: 'losandes',
  estado: 'activa',
  colorInstitucional: '#1f4e79',
}

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({ [REGISTRAR]: () => Response.json(REGISTRADA, { status: 201 }), ...respuestas })
  renderizar(<PantallaDeRegistroDeInstitucion cliente={api.cliente} />)
  return api
}

async function completar(usuario: ReturnType<typeof userEvent.setup>) {
  await usuario.type(screen.getByLabelText('Nombre de la institución'), 'I.E. Demo Los Andes')
  await usuario.type(screen.getByLabelText('Subdominio'), 'losandes')
  await usuario.type(screen.getByLabelText('Nombres y apellidos'), 'Rosa Mendoza Tito')
  await usuario.type(screen.getByLabelText('Correo electrónico'), 'direccion@losandes.edu.pe')
}

const registrar = () => screen.getByRole('button', { name: 'Registrar e invitar' })

describe('PantallaDeRegistroDeInstitucion: el formulario', () => {
  it('todos los campos tienen etiqueta; el tipo es un grupo de opciones', () => {
    mostrar()

    expect(screen.getByRole('heading', { level: 1, name: 'Registrar institución' })).toBeInTheDocument()
    expect(screen.getByLabelText('Nombre de la institución')).toBeInTheDocument()
    expect(screen.getByRole('group', { name: 'Tipo' })).toBeInTheDocument()
    expect(screen.getByLabelText('Pública (usa TUPA)')).toBeChecked()
    expect(screen.getByLabelText('Privada (usa tarifario)')).not.toBeChecked()
    expect(screen.getByLabelText('Subdominio')).toBeInTheDocument()
    expect(screen.getByLabelText('Logotipo')).toHaveAttribute('accept', 'image/png,image/jpeg,image/webp')
    expect(screen.getByLabelText('Color institucional')).toHaveValue('#1f4e79')
    expect(screen.getByLabelText('Nombres y apellidos')).toBeInTheDocument()
    expect(screen.getByLabelText('Correo electrónico')).toBeInTheDocument()
  })

  it('solo pide nombres y correo del primer administrador, nunca DNI ni celular', () => {
    mostrar()

    expect(screen.queryByLabelText(/DNI/i)).not.toBeInTheDocument()
    expect(screen.queryByLabelText(/celular/i)).not.toBeInTheDocument()
    // Enmienda 30: el personal ya no informa celular.
    expect(screen.getByText('Solo nombre y correo. La persona completa su DNI al aceptar la invitación.')).toBeInTheDocument()
    expect(screen.queryByText(/su celular/)).not.toBeInTheDocument()
  })

  it('no envía un formulario incompleto y señala los campos', async () => {
    const api = mostrar()

    await userEvent.click(registrar())

    expect(await screen.findByText('Escriba el nombre de la institución (al menos 3 caracteres).')).toBeInTheDocument()
    expect(screen.getByText('Escriba el subdominio.')).toBeInTheDocument()
    expect(screen.getByText('Escriba los nombres y apellidos.')).toBeInTheDocument()
    expect(screen.getByText('Escriba un correo electrónico válido.')).toBeInTheDocument()
    expect(api.veces(REGISTRAR)).toBe(0)
  })

  it('la vista previa muestra el nombre y la dirección que se están escribiendo', async () => {
    mostrar()
    const usuario = userEvent.setup()

    await usuario.type(screen.getByLabelText('Nombre de la institución'), 'I.E. Demo Los Andes')
    await usuario.type(screen.getByLabelText('Subdominio'), 'losandes')

    const vista = screen.getByRole('complementary', { name: 'Vista previa del encabezado' })
    expect(vista).toHaveTextContent('I.E. Demo Los Andes')
    expect(vista).toHaveTextContent('losandes.mesadepartesvirtual.win')
  })
})

describe('PantallaDeRegistroDeInstitucion: la ayuda del subdominio', () => {
  const campo = () => screen.getByLabelText('Subdominio')

  it('sin subdominio o con uno no válido no muestra ninguna dirección, solo el formato y los nombres reservados', async () => {
    mostrar()
    const usuario = userEvent.setup()

    // T476: el texto sale de la lista de nombresReservados.ts, que incluye `correo` (T463).
    expect(campo()).toHaveAccessibleDescription(/No se puede usar www, api, admin, app, mail, static, status ni correo\./)
    expect(campo()).not.toHaveAccessibleDescription(/Se usará como/)

    await usuario.type(campo(), 'Ab')
    expect(campo()).not.toHaveAccessibleDescription(/Se usará como/)
    expect(campo()).not.toHaveAccessibleDescription(/\.mesadepartesvirtual\.win/)

    await usuario.clear(campo())
    await usuario.type(campo(), '-mala-')
    expect(campo()).not.toHaveAccessibleDescription(/Se usará como/)
  })

  it('con un subdominio válido muestra la dirección que se usará', async () => {
    mostrar()
    const usuario = userEvent.setup()

    await usuario.type(campo(), 'losandes')

    expect(campo()).toHaveAccessibleDescription(/Se usará como losandes\.mesadepartesvirtual\.win\./)
  })

  it('la vista previa tampoco arma una dirección con un subdominio no válido', async () => {
    mostrar()
    const usuario = userEvent.setup()

    await usuario.type(campo(), 'Ab')

    const vista = screen.getByRole('complementary', { name: 'Vista previa del encabezado' })
    expect(vista).not.toHaveTextContent('Ab.mesadepartesvirtual.win')
    expect(vista).toHaveTextContent('subdominio.mesadepartesvirtual.win')
  })
})

describe('PantallaDeRegistroDeInstitucion: subdominio y color', () => {
  it('al salir del campo comprueba la disponibilidad y la informa', async () => {
    const api = mostrar({ [DISPONIBILIDAD]: () => Response.json({ disponible: true }) })
    const usuario = userEvent.setup()

    await usuario.type(screen.getByLabelText('Subdominio'), 'losandes')
    await usuario.tab()

    expect(await screen.findByText('Disponible.')).toBeInTheDocument()
    expect(new URL(api.solicitudDe(DISPONIBILIDAD).url).searchParams.get('valor')).toBe('losandes')
  })

  it.each([
    ['en_uso', 'Esa dirección ya está en uso. Elija otra.'],
    ['reservado', 'Esa dirección está reservada. Elija otra.'],
  ])('si el subdominio está %s lo explica', async (motivo, mensaje) => {
    mostrar({ [DISPONIBILIDAD]: () => Response.json({ disponible: false, motivo }) })
    const usuario = userEvent.setup()

    await usuario.type(screen.getByLabelText('Subdominio'), 'admin')
    await usuario.tab()

    expect(await screen.findByText(mensaje)).toBeInTheDocument()
  })

  it('un formato inválido se avisa sin llamar a la API', async () => {
    const api = mostrar()
    const usuario = userEvent.setup()

    await usuario.type(screen.getByLabelText('Subdominio'), 'Los_Andes')
    await usuario.tab()

    expect(await screen.findByText(/Use de 3 a 30 caracteres/)).toBeInTheDocument()
    expect(api.veces(DISPONIBILIDAD)).toBe(0)
  })

  it('informa si el color tiene contraste suficiente con el pergamino y bloquea el que no', async () => {
    const api = mostrar()
    expect(screen.getByText('Contraste suficiente con el pergamino para texto (WCAG AA).')).toBeInTheDocument()

    fireEvent.change(screen.getByLabelText('Color institucional'), { target: { value: '#ffffff' } })
    expect(screen.getByText('Contraste insuficiente con el pergamino. Elija un color más oscuro.')).toBeInTheDocument()

    const usuario = userEvent.setup()
    await completar(usuario)
    await usuario.click(registrar())
    expect(await screen.findByText('Elija un color más oscuro. Debe cumplir el contraste AA.')).toBeInTheDocument()
    expect(api.veces(REGISTRAR)).toBe(0)
  })
})

describe('PantallaDeRegistroDeInstitucion: registrar', () => {
  it('registra la institución con su primer administrador y vuelve a la lista (el mensaje lo muestra la pantalla 14)', async () => {
    const api = mostrar()
    const usuario = userEvent.setup()

    await completar(usuario)
    await usuario.click(registrar())

    // RNF-27: ver FlujoDeRegistrarInstitucion.test.tsx para el mensaje y el aviso del logotipo en la lista.
    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent(/^\/plataforma$/))
    expect(await api.cuerpoDe(REGISTRAR)).toEqual({
      nombre: 'I.E. Demo Los Andes',
      tipo: 'publica',
      subdominio: 'losandes',
      colorInstitucional: '#1f4e79',
      primerAdministrador: { nombres: 'Rosa Mendoza Tito', correo: 'direccion@losandes.edu.pe' },
    })
  })

  it('si el registro falla, se queda en el formulario con lo escrito (regla única al guardar, enmienda 7)', async () => {
    mostrar({ [REGISTRAR]: () => problema(422, 'validacion') })
    const usuario = userEvent.setup()

    await completar(usuario)
    await usuario.click(registrar())

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(screen.getByTestId('ruta')).not.toHaveTextContent(/^\/plataforma$/)
    expect(screen.getByDisplayValue('I.E. Demo Los Andes')).toBeInTheDocument()
    expect(screen.getByDisplayValue('direccion@losandes.edu.pe')).toBeInTheDocument()
  })

  it('T504: un 422 validacion con errores por campo marca cada campo, pone el mensaje junto a él y lleva el foco al primero', async () => {
    const cuerpo = {
      type: 'about:blank',
      title: 'validacion',
      status: 422,
      codigo: 'validacion',
      errores: [
        { campo: 'nombre', codigo: 'nombre_invalido' },
        { campo: 'primerAdministrador.correo', codigo: 'correo_no_disponible' },
      ],
    }
    mostrar({ [REGISTRAR]: () => new Response(JSON.stringify(cuerpo), { status: 422, headers: { 'Content-Type': 'application/problem+json' } }) })
    const usuario = userEvent.setup()

    await completar(usuario)
    await usuario.click(registrar())

    const nombre = await screen.findByLabelText('Nombre de la institución')
    await waitFor(() => expect(nombre).toHaveAttribute('aria-invalid', 'true'))
    expect(nombre).toHaveFocus()
    expect(screen.getByLabelText('Correo electrónico')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByText(mensajeParaCodigo('nombre_invalido'))).toBeInTheDocument()
    expect(screen.getByText(mensajeParaCodigo('correo_no_disponible'))).toBeInTheDocument()
    // No queda solo el aviso genérico de arriba.
    expect(screen.queryByText(mensajeParaCodigo('validacion'))).toBeNull()
  })

  it('envía el tipo privada cuando se elige', async () => {
    const api = mostrar()
    const usuario = userEvent.setup()

    await completar(usuario)
    await usuario.click(screen.getByLabelText('Privada (usa tarifario)'))
    await usuario.click(registrar())

    await waitFor(() => expect(api.veces(REGISTRAR)).toBe(1))
    expect(await api.cuerpoDe(REGISTRAR)).toMatchObject({ tipo: 'privada' })
  })

  it('después de registrar sube el logotipo ya ajustado (no el original) como archivo, en un cuerpo multipart', async () => {
    const api = mostrar({ [LOGOTIPO]: () => Response.json(REGISTRADA) })
    const usuario = userEvent.setup()
    const original = new File([new Uint8Array([137, 80, 78, 71])], 'logo.png', { type: 'image/png' })
    // En jsdom el `File` no se puede releer dentro de una solicitud de Node: se observa el campo que se adjunta.
    const adjuntar = vi.spyOn(FormData.prototype, 'append')

    await completar(usuario)
    await usuario.upload(screen.getByLabelText('Logotipo'), original)
    await screen.findByAltText('Vista previa del logotipo ajustado')
    await usuario.click(registrar())

    await waitFor(() => expect(api.veces(LOGOTIPO)).toBe(1))
    expect(api.solicitudDe(LOGOTIPO).headers.get('content-type')).toMatch(/^multipart\/form-data; boundary=/)
    const ajustado = (await vi.mocked(ajustarLogotipo).mock.results[0]?.value) as { archivo: File }
    expect(vi.mocked(ajustarLogotipo)).toHaveBeenCalledWith(original)
    // Por identidad: en jsdom todos los `File` se parecen entre sí para la igualdad estructural.
    const subido = adjuntar.mock.calls.find(([campo]) => campo === 'archivo')?.[1]
    expect(subido).toBe(ajustado.archivo)
    expect(subido).not.toBe(original)
    adjuntar.mockRestore()
  })

  it('muestra la vista previa del logotipo ya ajustado antes de guardar y avisa de la medida', async () => {
    mostrar()
    const usuario = userEvent.setup()

    await usuario.upload(screen.getByLabelText('Logotipo'), new File([new Uint8Array([1, 2, 3])], 'logo.png', { type: 'image/png' }))

    const vista = await screen.findByAltText('Vista previa del logotipo ajustado')
    expect(vista).toHaveAttribute('src', 'blob:vista-ajustada')
    expect(screen.getByText(/512 × 512 píxeles/)).toBeInTheDocument()
  })

  it('libera la vista previa anterior al elegir otro archivo', async () => {
    mostrar()
    const usuario = userEvent.setup()

    await usuario.upload(screen.getByLabelText('Logotipo'), new File([new Uint8Array([1])], 'uno.png', { type: 'image/png' }))
    await screen.findByAltText('Vista previa del logotipo ajustado')
    await usuario.upload(screen.getByLabelText('Logotipo'), new File([new Uint8Array([2])], 'dos.png', { type: 'image/png' }))

    await waitFor(() => expect(liberarDireccion).toHaveBeenCalledWith('blob:vista-ajustada'))
  })

  it('una imagen de más de 1 MB ya no se rechaza: el navegador la ajusta', async () => {
    mostrar()
    const usuario = userEvent.setup()
    const grande = new File([new Uint8Array(5_000_000)], 'foto.jpg', { type: 'image/jpeg' })

    await usuario.upload(screen.getByLabelText('Logotipo'), grande)

    expect(await screen.findByAltText('Vista previa del logotipo ajustado')).toBeInTheDocument()
    expect(vi.mocked(ajustarLogotipo)).toHaveBeenCalledWith(grande)
    expect(screen.queryByText(/supera el tamaño permitido/)).not.toBeInTheDocument()
  })

  it('un archivo de otro formato se rechaza antes de ajustarlo', async () => {
    mostrar()
    const usuario = userEvent.setup({ applyAccept: false })

    await usuario.upload(screen.getByLabelText('Logotipo'), new File(['<svg></svg>'], 'logo.svg', { type: 'image/svg+xml' }))

    expect(await screen.findByText('El logotipo debe ser una imagen PNG, JPEG o WebP.')).toBeInTheDocument()
    expect(vi.mocked(ajustarLogotipo)).not.toHaveBeenCalled()
    expect(screen.queryByAltText('Vista previa del logotipo ajustado')).not.toBeInTheDocument()
  })

  it('una imagen que el navegador no puede leer muestra su error, no deja vista previa y no sube nada', async () => {
    vi.mocked(ajustarLogotipo).mockRejectedValueOnce(
      new ErrorDeAjusteDeLogotipo('No pudimos leer la imagen. Elija un archivo PNG, JPEG o WebP en buen estado.'),
    )
    const api = mostrar({ [LOGOTIPO]: () => Response.json(REGISTRADA) })
    const usuario = userEvent.setup()

    await completar(usuario)
    await usuario.upload(screen.getByLabelText('Logotipo'), new File([new Uint8Array([1, 2])], 'rota.png', { type: 'image/png' }))

    expect(await screen.findByText('No pudimos leer la imagen. Elija un archivo PNG, JPEG o WebP en buen estado.')).toBeInTheDocument()
    expect(screen.queryByAltText('Vista previa del logotipo ajustado')).not.toBeInTheDocument()
    await usuario.click(registrar())
    await waitFor(() => expect(api.veces(REGISTRAR)).toBe(1))
    expect(api.veces(LOGOTIPO)).toBe(0)
  })

  it('mientras se ajusta la imagen no se puede registrar, para no perder el logotipo', async () => {
    let terminar: (valor: Awaited<ReturnType<typeof ajustarLogotipo>>) => void = () => undefined
    vi.mocked(ajustarLogotipo).mockImplementationOnce(() => new Promise((resolver) => (terminar = resolver)))
    mostrar()
    const usuario = userEvent.setup()

    await usuario.upload(screen.getByLabelText('Logotipo'), new File([new Uint8Array([1])], 'logo.png', { type: 'image/png' }))

    expect(registrar()).toBeDisabled()
    terminar({ archivo: new File([new Uint8Array([9])], 'logotipo.png', { type: 'image/png' }), tipo: 'image/png', ancho: 512, alto: 512 })
    await waitFor(() => expect(registrar()).toBeEnabled())
  })

  it('si el logotipo falla, la institución ya quedó registrada: vuelve a la lista sin duplicarla', async () => {
    const api = mostrar({ [LOGOTIPO]: () => problema(422, 'logotipo_dimensiones_invalidas') })
    const usuario = userEvent.setup()

    await completar(usuario)
    await usuario.upload(screen.getByLabelText('Logotipo'), new File([new Uint8Array([1, 2, 3])], 'logo.png', { type: 'image/png' }))
    await usuario.click(registrar())

    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent(/^\/plataforma$/))
    expect(api.veces(REGISTRAR)).toBe(1)
  })

  it.each([
    [409, 'subdominio_en_uso', 'Esa dirección ya está en uso. Elija otra.'],
    [422, 'subdominio_reservado', 'Esa dirección está reservada. Elija otra.'],
    [422, 'contraste_insuficiente', 'El color elegido tiene poco contraste con el fondo. Elija uno más oscuro.'],
  ])('con el error %i (%s) muestra el mensaje y permite corregir', async (estado, codigo, mensaje) => {
    mostrar({ [REGISTRAR]: () => problema(estado, codigo) })
    const usuario = userEvent.setup()

    await completar(usuario)
    await usuario.click(registrar())

    expect(await screen.findByRole('alert')).toHaveTextContent(mensaje)
    expect(registrar()).toBeEnabled()
  })

  it('mientras registra, el botón queda ocupado', async () => {
    mostrar({ [REGISTRAR]: () => new Promise<Response>(() => undefined) })
    const usuario = userEvent.setup()

    await completar(usuario)
    await usuario.click(registrar())

    expect(await screen.findByRole('button', { name: 'Registrar e invitar' })).toHaveAttribute('aria-busy', 'true')
  })
})
