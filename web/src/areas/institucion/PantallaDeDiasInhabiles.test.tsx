import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../pruebas/ayudas'
import { PantallaDeDiasInhabiles } from './PantallaDeDiasInhabiles'

const LISTAR = 'GET /admin/dias-inhabiles'
const CREAR = 'POST /admin/dias-inhabiles'
const ID_NAVIDAD = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b71'
const EDITAR = `PUT /admin/dias-inhabiles/${ID_NAVIDAD}`
const ELIMINAR = `DELETE /admin/dias-inhabiles/${ID_NAVIDAD}`

const DIAS = [
  { id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b70', fecha: '2099-12-08', motivo: 'Inmaculada Concepción' },
  { id: ID_NAVIDAD, fecha: '2099-12-25', motivo: 'Navidad' },
]

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [LISTAR]: () => Response.json(DIAS),
    [CREAR]: () => Response.json({ id: 'nuevo', fecha: '2100-01-01', motivo: 'Año Nuevo' }, { status: 201 }),
    [EDITAR]: () => Response.json({ id: ID_NAVIDAD, fecha: '2099-12-25', motivo: 'Navidad del Señor' }),
    [ELIMINAR]: () => new Response(null, { status: 204 }),
    ...respuestas,
  })
  renderizar(<PantallaDeDiasInhabiles cliente={api.cliente} />, { ruta: '/institucion/dias-inhabiles' })
  return api
}

async function escribirFecha(usuario: ReturnType<typeof userEvent.setup>, fecha: string, motivo: string) {
  const campo = await screen.findByLabelText('Fecha')
  await usuario.clear(campo)
  await usuario.type(campo, fecha)
  const campoMotivo = screen.getByLabelText('Motivo')
  await usuario.clear(campoMotivo)
  await usuario.type(campoMotivo, motivo)
}

/** Pantalla 27 (T126, FR-031): días inhábiles; no se admiten fechas pasadas ni repetidas. */
describe('PantallaDeDiasInhabiles', () => {
  it('lista las fechas con su motivo y las acciones de cada una', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { name: 'Días inhábiles' })).toBeInTheDocument()
    const filas = within(await screen.findByRole('table')).getAllByRole('row').slice(1)
    expect(within(filas[0]!).getByText('8 de diciembre de 2099')).toBeInTheDocument()
    expect(within(filas[0]!).getByText('Inmaculada Concepción')).toBeInTheDocument()
    expect(within(filas[1]!).getByRole('button', { name: 'Editar el día 25 de diciembre' })).toBeInTheDocument()
    expect(within(filas[1]!).getByRole('button', { name: 'Eliminar el día 25 de diciembre' })).toBeInTheDocument()
  })

  it('sin días explica qué se puede registrar', async () => {
    mostrar({ [LISTAR]: () => Response.json([]) })

    expect(await screen.findByText('No hay días inhábiles próximos')).toBeInTheDocument()
  })

  it('registra un día y lo anuncia', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await escribirFecha(usuario, '2100-01-01', 'Año Nuevo')

    await usuario.click(screen.getByRole('button', { name: 'Agregar día inhábil' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Día inhábil registrado para el 1 de enero (Año Nuevo).')
    expect(await api.cuerpoDe(CREAR)).toEqual({ fecha: '2100-01-01', motivo: 'Año Nuevo' })
    expect(screen.getByLabelText('Motivo')).toHaveValue('')
  })

  it('una fecha pasada no llama a la API y lo explica junto al campo', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await escribirFecha(usuario, '2020-11-10', 'Aniversario')

    await usuario.click(screen.getByRole('button', { name: 'Agregar día inhábil' }))

    expect(await screen.findByText('No se pueden registrar fechas pasadas. Elija hoy o una fecha posterior.')).toBeInTheDocument()
    expect(screen.getByLabelText('Fecha')).toHaveAttribute('aria-invalid', 'true')
    expect(api.veces(CREAR)).toBe(0)
  })

  it('un motivo de menos de 3 caracteres se corrige antes de enviar', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await escribirFecha(usuario, '2100-01-01', 'Ab')

    await usuario.click(screen.getByRole('button', { name: 'Agregar día inhábil' }))

    expect(await screen.findByText('El motivo debe tener entre 3 y 150 caracteres.')).toBeInTheDocument()
    expect(api.veces(CREAR)).toBe(0)
  })

  it('una fecha repetida se informa junto al campo', async () => {
    const usuario = userEvent.setup()
    mostrar({ [CREAR]: () => problema(409, 'dia_inhabil_duplicado') })
    await escribirFecha(usuario, '2099-12-25', 'Navidad')

    await usuario.click(screen.getByRole('button', { name: 'Agregar día inhábil' }))

    expect(await screen.findByText('Ya existe un día inhábil en esa fecha. Edite el existente o elija otra fecha.')).toBeInTheDocument()
    expect(screen.getByLabelText('Fecha')).toHaveAttribute('aria-invalid', 'true')
    // Regla única al guardar (RNF-27 b, enmienda 7): con el error, el formulario conserva lo escrito.
    expect(screen.getByLabelText('Fecha')).toHaveValue('2099-12-25')
    expect(screen.getByLabelText('Motivo')).toHaveValue('Navidad')
  })

  it('si la API dice que la fecha es pasada, lo muestra junto al campo', async () => {
    const usuario = userEvent.setup()
    mostrar({ [CREAR]: () => problema(422, 'fecha_pasada') })
    await escribirFecha(usuario, '2100-01-01', 'Año Nuevo')

    await usuario.click(screen.getByRole('button', { name: 'Agregar día inhábil' }))

    expect(await screen.findByText('No se pueden registrar fechas pasadas. Elija hoy o una fecha posterior.')).toBeInTheDocument()
  })

  it('Editar carga el día en el formulario y guarda con PUT', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.click(await screen.findByRole('button', { name: 'Editar el día 25 de diciembre' }))
    expect(screen.getByRole('heading', { name: 'Editar día inhábil' })).toBeInTheDocument()
    expect(screen.getByLabelText('Fecha')).toHaveValue('2099-12-25')
    await usuario.clear(screen.getByLabelText('Motivo'))
    await usuario.type(screen.getByLabelText('Motivo'), 'Navidad del Señor')
    await usuario.click(screen.getByRole('button', { name: 'Guardar cambios' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Día inhábil actualizado para el 25 de diciembre (Navidad del Señor).')
    expect(await api.cuerpoDe(EDITAR)).toEqual({ fecha: '2099-12-25', motivo: 'Navidad del Señor' })
  })

  it('Eliminar llama a la API y recarga la lista', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.click(await screen.findByRole('button', { name: 'Eliminar el día 25 de diciembre' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Día inhábil del 25 de diciembre eliminado.')
    expect(api.veces(ELIMINAR)).toBe(1)
    await waitFor(() => expect(api.veces(LISTAR)).toBe(2))
  })
})
