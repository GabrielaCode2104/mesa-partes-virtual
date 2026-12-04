import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../pruebas/ayudas'
import { PantallaDeBuscarAdministrado } from './PantallaDeBuscarAdministrado'

const BUSCAR = 'POST /admin/administrados/buscar'
const ID = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b90'
const RESTABLECER = `POST /admin/personal/${ID}/restablecer-segundo-factor`

const ENCONTRADO = { usuarioId: ID, nombres: 'María Elena Quispe Huamán', dniEnmascarado: '45••••23', segundoFactorActivo: true }

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [BUSCAR]: () => Response.json(ENCONTRADO),
    [RESTABLECER]: () => new Response(null, { status: 204 }),
    ...respuestas,
  })
  renderizar(<PantallaDeBuscarAdministrado cliente={api.cliente} />, { ruta: '/institucion/administrados' })
  return api
}

async function buscar(dni = '45879123') {
  const usuario = userEvent.setup()
  await usuario.type(screen.getByLabelText('DNI del administrado'), dni)
  await usuario.click(screen.getByRole('button', { name: 'Buscar' }))
  return usuario
}

/** Pantalla 29 (T126, FR-023): buscar a un administrado por DNI exacto en el cuerpo y restablecerle el segundo factor. */
describe('PantallaDeBuscarAdministrado', () => {
  it('explica el alcance: DNI exacto, sin listas y no sirve para el administrador de la institución', () => {
    mostrar()

    expect(screen.getByRole('heading', { name: 'Restablecer el segundo factor de un administrado' })).toBeInTheDocument()
    expect(screen.getByText(/Solo se busca por DNI exacto\. No hay listas ni búsquedas parciales\./)).toBeInTheDocument()
    expect(screen.getByText(/no sirve para el administrador de la institución/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Personal' })).toHaveAttribute('href', '/institucion')
  })

  it('envía el DNI solo en el cuerpo, nunca en la dirección, y muestra a la persona con su DNI enmascarado', async () => {
    const api = mostrar()
    await buscar()

    expect(await screen.findByText('María Elena Quispe Huamán')).toBeInTheDocument()
    expect(screen.getByText('DNI 45••••23')).toBeInTheDocument()
    expect(screen.getByText('ACTIVO')).toBeInTheDocument()
    expect(await api.cuerpoDe(BUSCAR)).toEqual({ dni: '45879123' })
    expect(api.solicitudDe(BUSCAR).url).not.toContain('45879123')
  })

  it('un DNI que no tiene 8 dígitos no llama a la API', async () => {
    const api = mostrar()
    await buscar('4587')

    expect(await screen.findByText('El DNI debe tener 8 dígitos.')).toBeInTheDocument()
    expect(api.veces(BUSCAR)).toBe(0)
  })

  it('sin resultados lo dice sin revelar nada más', async () => {
    mostrar({ [BUSCAR]: () => problema(404, 'no_encontrado') })
    await buscar('12345678')

    expect(await screen.findByRole('status')).toHaveTextContent('No se encontró un administrado con ese DNI en esta institución.')
  })

  it('el límite de búsquedas se explica con qué hacer', async () => {
    mostrar({ [BUSCAR]: () => problema(429, 'demasiadas_solicitudes') })
    await buscar()

    expect(await screen.findByRole('alert')).toHaveTextContent('Hizo demasiadas búsquedas seguidas. Espere unos minutos e intente de nuevo.')
  })

  it('un fallo de la búsqueda se informa y no deja resultados anteriores', async () => {
    mostrar({ [BUSCAR]: () => problema(500, 'error') })
    await buscar()

    expect(await screen.findByRole('alert')).toHaveTextContent('No se pudo completar la búsqueda. Revise su conexión e intente de nuevo.')
    expect(screen.queryByText('María Elena Quispe Huamán')).not.toBeInTheDocument()
  })

  it('si la persona no tiene segundo factor activo no ofrece restablecer', async () => {
    mostrar({ [BUSCAR]: () => Response.json({ ...ENCONTRADO, segundoFactorActivo: false }) })
    await buscar()

    expect(await screen.findByText('NO ACTIVADO')).toBeInTheDocument()
    expect(screen.getByText('Esta persona no tiene el segundo factor activo, así que no hay nada que restablecer.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Restablecer segundo factor' })).not.toBeInTheDocument()
  })

  it('restablecer exige la referencia y la confirmación, y avisa de la auditoría', async () => {
    const api = mostrar()
    const usuario = await buscar()
    await screen.findByText('María Elena Quispe Huamán')
    const boton = screen.getByRole('button', { name: 'Restablecer segundo factor' })
    expect(screen.getByText(/queda registrada en la auditoría/)).toBeInTheDocument()
    expect(boton).toBeDisabled()

    await usuario.type(screen.getByLabelText('Referencia de la solicitud de la persona'), 'Hoja de atención 118-2026')
    expect(boton).toBeDisabled()
    await usuario.click(screen.getByRole('checkbox'))
    expect(boton).toBeEnabled()
    await usuario.click(boton)

    expect(await screen.findByRole('status')).toHaveTextContent('Segundo factor restablecido.')
    expect(await api.cuerpoDe(RESTABLECER)).toEqual({ referenciaSolicitud: 'Hoja de atención 118-2026' })
    expect(screen.getByRole('button', { name: 'Buscar a otra persona' })).toBeInTheDocument()
  })

  it('si la API rechaza el restablecimiento, el mensaje se ve junto a la acción', async () => {
    mostrar({ [RESTABLECER]: () => problema(422, 'sin_segundo_factor') })
    const usuario = await buscar()
    await screen.findByText('María Elena Quispe Huamán')
    await usuario.type(screen.getByLabelText('Referencia de la solicitud de la persona'), 'Hoja 1')
    await usuario.click(screen.getByRole('checkbox'))

    await usuario.click(screen.getByRole('button', { name: 'Restablecer segundo factor' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('no tiene la verificación en dos pasos activa')
  })

  it('Buscar a otra persona vuelve al formulario vacío', async () => {
    mostrar()
    const usuario = await buscar()
    await screen.findByText('María Elena Quispe Huamán')
    await usuario.type(screen.getByLabelText('Referencia de la solicitud de la persona'), 'Hoja 1')
    await usuario.click(screen.getByRole('checkbox'))
    await usuario.click(screen.getByRole('button', { name: 'Restablecer segundo factor' }))

    await usuario.click(await screen.findByRole('button', { name: 'Buscar a otra persona' }))

    await waitFor(() => expect(screen.getByLabelText('DNI del administrado')).toHaveValue(''))
    expect(screen.queryByText('María Elena Quispe Huamán')).not.toBeInTheDocument()
  })
})
