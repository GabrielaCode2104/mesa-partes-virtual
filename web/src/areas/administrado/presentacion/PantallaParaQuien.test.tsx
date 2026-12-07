import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaParaQuien } from './PantallaParaQuien'

const TRAMITE = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b61'
const CREAR = 'POST /presentaciones/borradores'

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({ [CREAR]: () => Response.json({ id: 'b1' }, { status: 201 }), ...respuestas })
  renderizar(<PantallaParaQuien cliente={api.cliente} tramiteId={TRAMITE} />, { ruta: `/tramites/${TRAMITE}/presentar` })
  return api
}

/** Pantalla 60 (T245, FR-268, FR-269, RNF-16): paso 2 de 4, «¿Para quién es el trámite?». */
describe('PantallaParaQuien (pantalla 60)', () => {
  it('es el paso 2 de 4 y ofrece «Para mí» o «Para un estudiante que represento»', () => {
    mostrar()

    expect(screen.getByRole('heading', { level: 1, name: '¿Para quién es el trámite?' })).toBeInTheDocument()
    expect(screen.getByText('Paso 2 de 4')).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Para mí' })).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Para un estudiante que represento' })).toBeInTheDocument()
  })

  it('T415: en escritorio es el paso 2 de la columna de 45 rem, con «Volver» al trámite y «Continuar» al ancho de su texto (RNF-31)', () => {
    mostrar()

    expect(document.querySelector('[data-ancho="asistente"]')).toHaveClass('lg:max-w-[45rem]')
    const pasos = within(screen.getByRole('list', { name: 'Pasos para presentar el trámite' })).getAllByRole('listitem')
    expect(pasos[1]).toHaveAttribute('aria-current', 'step')
    expect(screen.getByRole('link', { name: 'Volver' })).toHaveAttribute('href', `/tramites/${TRAMITE}`)
    expect(screen.getByRole('button', { name: 'Continuar' })).toHaveClass('lg:w-auto')
  })

  it('T415: con el trámite conocido las migas y el resumen dicen su nombre y su costo', async () => {
    mostrar({
      [`GET /tramites/${TRAMITE}`]: () =>
        Response.json({ id: TRAMITE, nombre: 'Certificado de estudios', descripcion: 'Documento.', costo: '30.00', plazoDiasHabiles: 5, area: 'Secretaría', requisitos: [] }),
    })

    expect(await screen.findByRole('link', { name: 'Certificado de estudios' })).toHaveAttribute('href', `/tramites/${TRAMITE}`)
    expect(screen.getByText(/S\/ 30\.00/)).toBeInTheDocument()
  })

  it('T415: «Apoderado» explica que se pedirá la carta poder en el siguiente paso', async () => {
    const usuario = userEvent.setup()
    mostrar()

    await usuario.click(screen.getByRole('radio', { name: 'Para un estudiante que represento' }))
    await usuario.click(screen.getByRole('radio', { name: 'Apoderado' }))

    expect(screen.getByText('Como apoderado deberá adjuntar una carta poder simple en el siguiente paso.')).toBeInTheDocument()
  })

  it('T424: la relación son tres opciones segmentadas, como radios de un grupo con nombre, y no un desplegable', async () => {
    const usuario = userEvent.setup()
    mostrar()

    await usuario.click(screen.getByRole('radio', { name: 'Para un estudiante que represento' }))

    const grupo = screen.getByRole('radiogroup', { name: 'Su relación con el estudiante' })
    expect(within(grupo).getAllByRole('radio').map((radio) => radio.getAttribute('value'))).toEqual(['padre', 'madre', 'apoderado'])
    expect(within(grupo).getAllByRole('radio').map((radio) => (radio as HTMLInputElement).checked)).toEqual([false, false, false])
    expect(screen.queryByRole('combobox')).not.toBeInTheDocument()

    await usuario.click(within(grupo).getByRole('radio', { name: 'Madre' }))
    expect(within(grupo).getByRole('radio', { name: 'Madre' })).toBeChecked()
    expect(within(grupo).getByRole('radio', { name: 'Apoderado' })).not.toBeChecked()
  })

  it('T424: la línea del solicitante usa el nombre de la sesión y dice que no se pide copia del DNI', async () => {
    mostrar({ 'GET /auth/sesion': () => Response.json({ estado: 'activa', roles: ['administrado'], nombres: 'María Elena Quispe Huamán' }) })

    expect(await screen.findByText('María Elena Quispe Huamán', { selector: 'strong' })).toBeInTheDocument()
    expect(screen.getByText(/, titular de esta casilla\. No le pedimos copia de su DNI\./)).toBeInTheDocument()
    expect(screen.queryByText(/dueña o dueño/)).not.toBeInTheDocument()
  })

  it('T424: sin el nombre de la sesión no muestra la línea del solicitante', async () => {
    mostrar()
    await screen.findByRole('heading', { level: 1, name: '¿Para quién es el trámite?' })

    expect(screen.queryByText(/titular de esta casilla/)).not.toBeInTheDocument()
  })

  it('T424: «Continuar» sin elegir la relación señala el grupo, con el foco y el error enlazado', async () => {
    const usuario = userEvent.setup()
    mostrar()

    await usuario.click(screen.getByRole('radio', { name: 'Para un estudiante que represento' }))
    await usuario.type(screen.getByLabelText('Nombres y apellidos del estudiante'), 'Luis Quispe Ramos')
    await usuario.type(screen.getByLabelText('DNI del estudiante'), '71234567')
    await usuario.click(screen.getByRole('button', { name: 'Continuar' }))

    const alerta = await screen.findByRole('alert')
    const grupo = screen.getByRole('radiogroup', { name: 'Su relación con el estudiante' })
    expect(alerta).toHaveTextContent('Elija su relación con el estudiante.')
    expect(grupo).toHaveAttribute('aria-invalid', 'true')
    expect(grupo).toHaveFocus()
    expect(grupo.getAttribute('aria-describedby')).toContain(alerta.id)
  })

  it('para mí como exalumno crea el borrador con el año de egreso y lleva a adjuntar', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.click(screen.getByRole('radio', { name: 'Para mí' }))
    await usuario.click(screen.getByRole('radio', { name: 'Exalumno' }))
    await usuario.type(screen.getByLabelText('Año de egreso'), '2019')
    await usuario.click(screen.getByRole('button', { name: 'Continuar' }))

    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent('/presentar/b1/documentos'))
    expect(await api.cuerpoDe(CREAR)).toEqual({
      tramiteId: TRAMITE,
      paraQuien: 'propio',
      condicionPropia: { situacion: 'exalumno', anioEgreso: 2019 },
    })
  })

  it('en representación envía los datos del estudiante y la relación elegida', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.click(screen.getByRole('radio', { name: 'Para un estudiante que represento' }))
    await usuario.type(screen.getByLabelText('Nombres y apellidos del estudiante'), 'Luis Quispe Ramos')
    await usuario.type(screen.getByLabelText('DNI del estudiante'), '71234567')
    await usuario.click(screen.getByRole('radio', { name: 'Estudiante' }))
    await usuario.type(screen.getByLabelText('Grado'), '3.º de secundaria')
    await usuario.click(screen.getByRole('radio', { name: 'Apoderado' }))
    await usuario.click(screen.getByRole('button', { name: 'Continuar' }))

    await waitFor(() => expect(api.veces(CREAR)).toBe(1))
    expect(await api.cuerpoDe(CREAR)).toEqual({
      tramiteId: TRAMITE,
      paraQuien: 'representacion',
      beneficiario: { nombres: 'Luis Quispe Ramos', dni: '71234567', situacion: 'estudiante', grado: '3.º de secundaria' },
      relacion: 'apoderado',
    })
  })

  it('sin elegir para quién avisa con el foco en el mensaje y no llama a la API', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.click(screen.getByRole('button', { name: 'Continuar' }))

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('Elija para quién es el trámite')
    expect(alerta).toHaveFocus()
    expect(api.veces(CREAR)).toBe(0)
  })

  /** Llena la representación con un estudiante exalumno; el DNI y los nombres se pueden cambiar. */
  async function llenarRepresentacion(usuario: ReturnType<typeof userEvent.setup>, { dni = '40123456', nombres = 'Luis Quispe Ramos' } = {}) {
    await usuario.click(screen.getByRole('radio', { name: 'Para un estudiante que represento' }))
    if (nombres !== '') await usuario.type(screen.getByLabelText('Nombres y apellidos del estudiante'), nombres)
    await usuario.type(screen.getByLabelText('DNI del estudiante'), dni)
    await usuario.click(screen.getByRole('radio', { name: 'Exalumno' }))
    await usuario.type(screen.getByLabelText('Año de egreso'), '2020')
    await usuario.click(screen.getByRole('radio', { name: 'Madre' }))
  }

  /** Respuesta 422 `validacion` de la API con los errores por campo (`campo` y `codigo`). */
  function validacion(...campos: string[]): Response {
    return new Response(
      JSON.stringify({
        type: 'about:blank',
        title: 'Revise los datos ingresados.',
        status: 422,
        codigo: 'validacion',
        errores: campos.map((campo) => ({ campo, codigo: 'valor_invalido' })),
      }),
      { status: 422, headers: { 'Content-Type': 'application/problem+json' } },
    )
  }

  /** El error de un campo está junto a él, enlazado con `aria-describedby`, y el foco está en el campo (RNF-29 c). */
  function esperarErrorJuntoAlCampo(campo: HTMLElement, texto: string | RegExp) {
    expect(campo).toHaveAttribute('aria-invalid', 'true')
    expect(campo).toHaveFocus()
    const alerta = screen.getByRole('alert')
    expect(alerta).toHaveTextContent(texto)
    expect(campo.getAttribute('aria-describedby')).toContain(alerta.id)
  }

  it('un DNI que no tiene 8 dígitos se señala junto al campo, con el foco en él y sin llamar a la API', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await llenarRepresentacion(usuario, { dni: '7123' })
    await usuario.click(screen.getByRole('button', { name: 'Continuar' }))

    await screen.findByRole('alert')
    esperarErrorJuntoAlCampo(screen.getByLabelText('DNI del estudiante'), 'El DNI del estudiante tiene 8 dígitos')
    expect(api.veces(CREAR)).toBe(0)
  })

  it('un DNI igual al del solicitante muestra el mensaje del servidor junto al campo, con el foco en él y conserva lo escrito', async () => {
    const usuario = userEvent.setup()
    mostrar({ [CREAR]: () => problema(422, 'dni_igual_al_solicitante') })

    await llenarRepresentacion(usuario)
    await usuario.click(screen.getByRole('button', { name: 'Continuar' }))

    await screen.findByRole('alert')
    const dni = screen.getByLabelText('DNI del estudiante')
    esperarErrorJuntoAlCampo(dni, 'Elija la opción «Para mí» si el trámite es para usted.')
    expect(dni).toHaveValue('40123456')
  })

  it.each([
    ['beneficiario.dni', 'DNI del estudiante', 'El DNI del estudiante tiene 8 dígitos'],
    ['beneficiario.nombres', 'Nombres y apellidos del estudiante', 'Escriba los nombres y apellidos del estudiante.'],
    ['beneficiario.anioEgreso', 'Año de egreso', 'Escriba el año de egreso con cuatro cifras'],
    ['relacion', 'Su relación con el estudiante', 'Elija su relación con el estudiante.'],
  ])('el error de %s que devuelve la API se muestra junto a «%s» con el foco en el campo', async (campoDeLaApi, etiqueta, texto) => {
    const usuario = userEvent.setup()
    mostrar({ [CREAR]: () => validacion(campoDeLaApi) })

    await llenarRepresentacion(usuario)
    await usuario.click(screen.getByRole('button', { name: 'Continuar' }))

    await screen.findByRole('alert')
    esperarErrorJuntoAlCampo(screen.getByLabelText(etiqueta), texto)
    expect(screen.getAllByRole('alert')).toHaveLength(1)
  })

  it('el error del grado que devuelve la API se muestra junto al grado de quien presenta para sí', async () => {
    const usuario = userEvent.setup()
    mostrar({ [CREAR]: () => validacion('condicionPropia.grado') })

    await usuario.click(screen.getByRole('radio', { name: 'Para mí' }))
    await usuario.click(screen.getByRole('radio', { name: 'Estudiante' }))
    await usuario.type(screen.getByLabelText('Grado'), '3.º de secundaria')
    await usuario.click(screen.getByRole('button', { name: 'Continuar' }))

    await screen.findByRole('alert')
    esperarErrorJuntoAlCampo(screen.getByLabelText('Grado'), 'Escriba el grado que cursa.')
  })

  it('un campo que la pantalla no tiene deja el aviso general con el foco en el mensaje', async () => {
    const usuario = userEvent.setup()
    mostrar({ [CREAR]: () => validacion('campoDesconocido') })

    await llenarRepresentacion(usuario)
    await usuario.click(screen.getByRole('button', { name: 'Continuar' }))

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('Algunos datos no son válidos')
    expect(alerta).toHaveFocus()
    expect(screen.getByLabelText('DNI del estudiante')).not.toHaveAttribute('aria-invalid')
  })

  it('al corregir el campo se quita su error', async () => {
    const usuario = userEvent.setup()
    mostrar({ [CREAR]: () => problema(422, 'dni_igual_al_solicitante') })

    await llenarRepresentacion(usuario)
    await usuario.click(screen.getByRole('button', { name: 'Continuar' }))
    await screen.findByRole('alert')

    await usuario.type(screen.getByLabelText('DNI del estudiante'), '{Backspace}')

    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(screen.getByLabelText('DNI del estudiante')).not.toHaveAttribute('aria-invalid')
  })
})
