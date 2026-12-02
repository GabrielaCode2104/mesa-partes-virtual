import { screen, waitFor } from '@testing-library/react'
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
    await usuario.selectOptions(screen.getByLabelText('Su relación con el estudiante'), 'apoderado')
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
    expect(api.total()).toBe(0)
  })

  it('un DNI que no tiene 8 dígitos se señala sin llamar a la API', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.click(screen.getByRole('radio', { name: 'Para un estudiante que represento' }))
    await usuario.type(screen.getByLabelText('Nombres y apellidos del estudiante'), 'Luis Quispe Ramos')
    await usuario.type(screen.getByLabelText('DNI del estudiante'), '7123')
    await usuario.click(screen.getByRole('radio', { name: 'Exalumno' }))
    await usuario.type(screen.getByLabelText('Año de egreso'), '2020')
    await usuario.selectOptions(screen.getByLabelText('Su relación con el estudiante'), 'madre')
    await usuario.click(screen.getByRole('button', { name: 'Continuar' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('El DNI del estudiante tiene 8 dígitos')
    expect(api.total()).toBe(0)
  })

  it('un DNI igual al del solicitante muestra el mensaje del servidor con el foco y conserva lo escrito', async () => {
    const usuario = userEvent.setup()
    mostrar({ [CREAR]: () => problema(422, 'dni_igual_al_solicitante') })

    await usuario.click(screen.getByRole('radio', { name: 'Para un estudiante que represento' }))
    await usuario.type(screen.getByLabelText('Nombres y apellidos del estudiante'), 'Luis Quispe Ramos')
    await usuario.type(screen.getByLabelText('DNI del estudiante'), '40123456')
    await usuario.click(screen.getByRole('radio', { name: 'Exalumno' }))
    await usuario.type(screen.getByLabelText('Año de egreso'), '2020')
    await usuario.selectOptions(screen.getByLabelText('Su relación con el estudiante'), 'madre')
    await usuario.click(screen.getByRole('button', { name: 'Continuar' }))

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('Elija la opción «Para mí» si el trámite es para usted.')
    expect(alerta).toHaveFocus()
    expect(screen.getByLabelText('DNI del estudiante')).toHaveValue('40123456')
  })
})
