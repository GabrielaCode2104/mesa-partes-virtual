import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../pruebas/ayudas'
import { PantallaDeInvitarPersonal } from './PantallaDeInvitarPersonal'

const AREAS = 'GET /admin/areas'
const INVITAR = 'POST /admin/personal'
const ID_SECRETARIA = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b51'
const ID_DIRECCION = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b52'

const LISTA_DE_AREAS = [
  { id: ID_SECRETARIA, nombre: 'Secretaría', activa: true },
  { id: ID_DIRECCION, nombre: 'Dirección', activa: true },
  { id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b53', nombre: 'Tesorería', activa: false },
]

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [AREAS]: () => Response.json(LISTA_DE_AREAS),
    [INVITAR]: () =>
      Response.json(
        { usuarioId: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b60', nombres: 'Marco Quispe Salas', rol: 'mesa_partes', estado: 'invitado', segundoFactorActivo: false },
        { status: 201 },
      ),
    ...respuestas,
  })
  renderizar(<PantallaDeInvitarPersonal cliente={api.cliente} />, { ruta: '/institucion/personal/invitar' })
  return api
}

async function llenar(usuario: ReturnType<typeof userEvent.setup>) {
  await usuario.type(await screen.findByLabelText('Nombres y apellidos'), 'Marco Quispe Salas')
  await usuario.type(screen.getByLabelText('Correo electrónico'), 'marco.quispe@losandes.edu.pe')
}

/** Pantalla 24 (T126, FR-028): invitar personal; el rol de administrador pide una confirmación adicional y avisa de la auditoría. */
describe('PantallaDeInvitarPersonal', () => {
  it('ofrece los roles de personal y solo las áreas activas', async () => {
    mostrar()

    const rol = await screen.findByLabelText('Rol')
    expect(Array.from((rol as HTMLSelectElement).options).map((o) => o.text)).toEqual([
      'Mesa de partes',
      'Responsable de área',
      'Director',
      'Administrador de la institución',
    ])
    await waitFor(() =>
      expect(Array.from((screen.getByLabelText('Área') as HTMLSelectElement).options).map((o) => o.text)).toEqual(['Secretaría', 'Dirección']),
    )
    expect(screen.getByRole('link', { name: 'Cancelar' })).toHaveAttribute('href', '/institucion')
  })

  it('envía la invitación con el rol y el área elegidos y vuelve a la lista de personal (T167)', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await llenar(usuario)
    await screen.findByRole('option', { name: 'Dirección' })

    await usuario.selectOptions(screen.getByLabelText('Rol'), 'Director')
    await usuario.selectOptions(screen.getByLabelText('Área'), 'Dirección')
    await usuario.click(screen.getByRole('button', { name: 'Enviar invitación' }))

    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent('/institucion'))
    expect(screen.getByTestId('ruta')).not.toHaveTextContent('/institucion/personal/invitar')
    expect(await api.cuerpoDe(INVITAR)).toEqual({
      nombres: 'Marco Quispe Salas',
      correo: 'marco.quispe@losandes.edu.pe',
      rol: 'director',
      areaId: ID_DIRECCION,
    })
  })

  it('con nombres vacíos o un correo mal escrito no llama a la API y explica qué corregir', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await usuario.type(await screen.findByLabelText('Correo electrónico'), 'marco.quispe@')

    await usuario.click(screen.getByRole('button', { name: 'Enviar invitación' }))

    expect(await screen.findByText('Escriba los nombres y apellidos de la persona.')).toBeInTheDocument()
    expect(screen.getByText('Escriba un correo válido, por ejemplo nombre@institucion.edu.pe.')).toBeInTheDocument()
    expect(screen.getByLabelText('Correo electrónico')).toHaveAttribute('aria-invalid', 'true')
    expect(api.veces(INVITAR)).toBe(0)
  })

  it('el rol de administrador avisa del alcance y de la auditoría, y bloquea el envío hasta confirmar', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await llenar(usuario)

    await usuario.selectOptions(screen.getByLabelText('Rol'), 'Administrador de la institución')

    expect(screen.getByText(/Va a invitar a un administrador de la institución/)).toBeInTheDocument()
    expect(screen.getByText(/La invitación queda registrada en la auditoría/)).toBeInTheDocument()
    const enviar = screen.getByRole('button', { name: 'Enviar invitación' })
    expect(enviar).toBeDisabled()

    await usuario.click(screen.getByRole('checkbox', { name: 'Confirmo que esta persona debe ser administradora de la institución.' }))
    expect(enviar).toBeEnabled()
    await usuario.click(enviar)

    await waitFor(() => expect(api.veces(INVITAR)).toBe(1))
    expect(await api.cuerpoDe(INVITAR)).toMatchObject({ rol: 'administrador_institucion' })
  })

  it('al volver a otro rol quita el aviso y la confirmación', async () => {
    const usuario = userEvent.setup()
    mostrar()
    await usuario.selectOptions(await screen.findByLabelText('Rol'), 'Administrador de la institución')

    await usuario.selectOptions(screen.getByLabelText('Rol'), 'Mesa de partes')

    expect(screen.queryByText(/Va a invitar a un administrador/)).not.toBeInTheDocument()
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument()
  })

  it('si la API rechaza los datos lo informa en un aviso de error', async () => {
    const usuario = userEvent.setup()
    mostrar({ [INVITAR]: () => problema(422, 'validacion') })
    await llenar(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Enviar invitación' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Algunos datos no son válidos')
    expect(screen.getByTestId('ruta')).toHaveTextContent('/institucion/personal/invitar')
    // Regla única al guardar (RNF-27 b, enmienda 7): con el error, el formulario conserva lo escrito.
    expect(screen.getByLabelText('Nombres y apellidos')).toHaveValue('Marco Quispe Salas')
    expect(screen.getByLabelText('Correo electrónico')).toHaveValue('marco.quispe@losandes.edu.pe')
  })

  it('explica qué ocurre después de invitar', async () => {
    mostrar()

    expect(await screen.findByText('La persona recibe un correo con un enlace de un solo uso.')).toBeInTheDocument()
  })

  it('dice que la persona completa solo su DNI y verifica su correo, sin celular (enmienda 30)', async () => {
    mostrar()

    expect(
      await screen.findByText('La persona activa su cuenta con el enlace que recibe por correo y completa su DNI al aceptar.'),
    ).toBeInTheDocument()
    expect(screen.getByText('Si aún no tiene cuenta, crea su contraseña y verifica su correo.')).toBeInTheDocument()
    expect(screen.queryByText(/celular/i)).not.toBeInTheDocument()
  })
})
