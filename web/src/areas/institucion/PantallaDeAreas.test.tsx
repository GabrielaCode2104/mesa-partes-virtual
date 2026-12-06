import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../pruebas/ayudas'
import { PantallaDeAreas } from './PantallaDeAreas'

const LISTAR = 'GET /admin/areas'
const CREAR = 'POST /admin/areas'
const ID_DIRECCION = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b52'
const EDITAR = `PUT /admin/areas/${ID_DIRECCION}`
const DESACTIVAR = `POST /admin/areas/${ID_DIRECCION}/desactivar`

const AREAS = [
  { id: ID_DIRECCION, nombre: 'Dirección', activa: true, personasQueAtienden: 1 },
  { id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b53', nombre: 'Tesorería', activa: false, personasQueAtienden: 0 },
]

/** Con Archivo y Biblioteca activas sin nadie que las atienda (enmienda 19 del módulo 2, FR-293). */
const AREAS_SIN_PERSONAL = [
  { id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b54', nombre: 'Archivo', activa: true, personasQueAtienden: 0 },
  { id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b55', nombre: 'Biblioteca', activa: true, personasQueAtienden: 0 },
  ...AREAS,
]

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [LISTAR]: () => Response.json(AREAS),
    [CREAR]: () => Response.json({ id: 'nueva', nombre: 'Archivo central', activa: true }, { status: 201 }),
    [EDITAR]: () => Response.json({ id: ID_DIRECCION, nombre: 'Dirección general', activa: true }),
    [DESACTIVAR]: () => Response.json({ id: ID_DIRECCION, nombre: 'Dirección', activa: false }),
    ...respuestas,
  })
  renderizar(<PantallaDeAreas cliente={api.cliente} />, { ruta: '/institucion/areas' })
  return api
}

/** Pantalla 23 (T126, FR-027): lista de áreas y formulario de nueva área. */
describe('PantallaDeAreas', () => {
  it('lista las áreas con su estado en texto; las desactivadas solo se pueden editar', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { name: 'Áreas de la institución' })).toBeInTheDocument()
    const filas = within(await screen.findByRole('table')).getAllByRole('row').slice(1)
    expect(within(filas[0]!).getByText('ACTIVA')).toBeInTheDocument()
    expect(within(filas[0]!).getByRole('button', { name: 'Desactivar el área Dirección' })).toBeInTheDocument()
    expect(within(filas[1]!).getByText('DESACTIVADA')).toBeInTheDocument()
    expect(within(filas[1]!).getByRole('button', { name: 'Editar el área Tesorería' })).toBeInTheDocument()
    expect(within(filas[1]!).queryByRole('button', { name: /Desactivar/ })).not.toBeInTheDocument()
  })

  it('alerta las áreas activas sin quien las atienda y lo marca en su fila (T403)', async () => {
    mostrar({ [LISTAR]: () => Response.json(AREAS_SIN_PERSONAL) })

    const alerta = within(await screen.findByRole('region', { name: 'Áreas sin personal' }))
    expect(alerta.getByText('Nadie atiende estas áreas y no se les pueden derivar expedientes. Asigne un responsable de área o un director con esa área.')).toBeInTheDocument()
    expect(alerta.getAllByRole('listitem').map((item) => item.textContent)).toEqual(['Archivo', 'Biblioteca'])
    const filas = within(screen.getByRole('table')).getAllByRole('row').slice(1)
    expect(within(filas[0]!).getByText('Sin personal')).toBeInTheDocument()
    expect(within(filas[1]!).getByText('Sin personal')).toBeInTheDocument()
    expect(within(filas[2]!).queryByText('Sin personal')).not.toBeInTheDocument() // Dirección tiene a una persona
    expect(within(filas[3]!).queryByText('Sin personal')).not.toBeInTheDocument() // Tesorería está desactivada
  })

  it('sin áreas activas sin personal no hay alerta (T403)', async () => {
    mostrar()

    await screen.findByRole('table')
    expect(screen.queryByRole('region', { name: 'Áreas sin personal' })).not.toBeInTheDocument()
    expect(screen.queryByText('Sin personal')).not.toBeInTheDocument()
  })

  it('sin áreas explica cómo empezar', async () => {
    mostrar({ [LISTAR]: () => Response.json([]) })

    expect(await screen.findByText('Aún no hay áreas')).toBeInTheDocument()
    expect(screen.getByLabelText('Nombre del área')).toBeInTheDocument()
  })

  it('crea un área, la anuncia y vacía el formulario', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.type(await screen.findByLabelText('Nombre del área'), '  Archivo central ')
    await usuario.click(screen.getByRole('button', { name: 'Crear área' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Área «Archivo central» creada.')
    expect(await api.cuerpoDe(CREAR)).toEqual({ nombre: 'Archivo central' })
    expect(screen.getByLabelText('Nombre del área')).toHaveValue('')
    await waitFor(() => expect(api.veces(LISTAR)).toBe(2))
  })

  it('un nombre de menos de 2 caracteres no llama a la API y muestra el error junto al campo', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.type(await screen.findByLabelText('Nombre del área'), 'A')
    await usuario.click(screen.getByRole('button', { name: 'Crear área' }))

    expect(await screen.findByText('El nombre del área debe tener entre 2 y 100 caracteres.')).toBeInTheDocument()
    expect(screen.getByLabelText('Nombre del área')).toHaveAttribute('aria-invalid', 'true')
    expect(api.veces(CREAR)).toBe(0)
  })

  it('un nombre repetido se informa con el mensaje de la API', async () => {
    const usuario = userEvent.setup()
    mostrar({ [CREAR]: () => problema(409, 'area_duplicada') })

    await usuario.type(await screen.findByLabelText('Nombre del área'), 'Dirección')
    await usuario.click(screen.getByRole('button', { name: 'Crear área' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Ya existe un área con ese nombre. Elija otro nombre.')
    // Regla única al guardar (RNF-27 b, enmienda 7): con el error, el formulario conserva lo escrito.
    expect(screen.getByLabelText('Nombre del área')).toHaveValue('Dirección')
  })

  it('Editar carga el área en el formulario y guarda con PUT', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.click(await screen.findByRole('button', { name: 'Editar el área Dirección' }))
    expect(screen.getByRole('heading', { name: 'Editar área' })).toBeInTheDocument()
    expect(screen.getByLabelText('Nombre del área')).toHaveValue('Dirección')
    await usuario.clear(screen.getByLabelText('Nombre del área'))
    await usuario.type(screen.getByLabelText('Nombre del área'), 'Dirección general')
    await usuario.click(screen.getByRole('button', { name: 'Guardar cambios' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Área «Dirección general» actualizada.')
    expect(await api.cuerpoDe(EDITAR)).toEqual({ nombre: 'Dirección general' })
    expect(screen.getByRole('heading', { name: 'Nueva área' })).toBeInTheDocument()
  })

  it('Desactivar llama a la API, anuncia el resultado y recarga la lista', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.click(await screen.findByRole('button', { name: 'Desactivar el área Dirección' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Área «Dirección» desactivada. Su historial se conserva.')
    expect(api.veces(DESACTIVAR)).toBe(1)
    await waitFor(() => expect(api.veces(LISTAR)).toBe(2))
  })

  it('Limpiar vacía el formulario', async () => {
    const usuario = userEvent.setup()
    mostrar()
    await usuario.type(await screen.findByLabelText('Nombre del área'), 'Archivo')

    await usuario.click(screen.getByRole('button', { name: 'Limpiar' }))

    expect(screen.getByLabelText('Nombre del área')).toHaveValue('')
  })
})
