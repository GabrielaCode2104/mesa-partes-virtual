import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { problema, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeListaDeInstituciones } from './PantallaDeListaDeInstituciones'
import { PantallaDeRegistroDeInstitucion } from './PantallaDeRegistroDeInstitucion'

// jsdom no tiene `canvas`: el ajuste se prueba en ajusteDeLogotipo.test.ts (T468).
vi.mock('./ajusteDeLogotipo', async (original) => ({
  ...(await original<typeof import('./ajusteDeLogotipo')>()),
  ajustarLogotipo: vi.fn(async () => ({
    archivo: new File([new Uint8Array([9, 9, 9])], 'logotipo.png', { type: 'image/png' }),
    tipo: 'image/png',
    ancho: 512,
    alto: 512,
  })),
}))

beforeEach(() => {
  Object.defineProperty(URL, 'createObjectURL', { value: vi.fn(() => 'blob:vista-ajustada'), configurable: true, writable: true })
  Object.defineProperty(URL, 'revokeObjectURL', { value: vi.fn(), configurable: true, writable: true })
})

afterEach(() => {
  Reflect.deleteProperty(URL, 'createObjectURL')
  Reflect.deleteProperty(URL, 'revokeObjectURL')
})

const ID = '3fa85f64-5717-4562-b3fc-2c963f66afa6'
const REGISTRADA = { id: ID, nombre: 'I.E. Demo Los Andes', tipo: 'publica', subdominio: 'losandes', estado: 'activa', colorInstitucional: '#1f4e79' }

/** Muestra las pantallas 8 y 14 en sus rutas reales para recorrer el registro completo (RNF-27, enmienda 6). */
function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  let registrada = false
  const api = simularApi({
    'GET /plataforma/instituciones': () =>
      Response.json({ instituciones: registrada ? [{ ...REGISTRADA, tieneAdministrador: false }] : [], superadministradoresActivos: 1 }),
    'POST /plataforma/instituciones': () => {
      registrada = true
      return Response.json(REGISTRADA, { status: 201 })
    },
    ...respuestas,
  })
  const enrutador = createMemoryRouter(
    [
      { path: '/plataforma', element: <PantallaDeListaDeInstituciones cliente={api.cliente} /> },
      { path: '/plataforma/instituciones/nueva', element: <PantallaDeRegistroDeInstitucion cliente={api.cliente} /> },
    ],
    { initialEntries: ['/plataforma/instituciones/nueva'] },
  )
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })}>
      <RouterProvider router={enrutador} />
    </QueryClientProvider>,
  )
  return { api, enrutador }
}

async function registrar(conLogotipo = false) {
  const usuario = userEvent.setup()
  await usuario.type(screen.getByLabelText('Nombre de la institución'), 'I.E. Demo Los Andes')
  await usuario.type(screen.getByLabelText('Subdominio'), 'losandes')
  await usuario.type(screen.getByLabelText('Nombres y apellidos'), 'Rosa Mendoza Tito')
  await usuario.type(screen.getByLabelText('Correo electrónico'), 'direccion@losandes.edu.pe')
  if (conLogotipo) {
    await usuario.upload(screen.getByLabelText('Logotipo'), new File([new Uint8Array([1, 2, 3])], 'logo.png', { type: 'image/png' }))
  }
  await usuario.click(screen.getByRole('button', { name: 'Registrar e invitar' }))
}

describe('flujo de registrar una institución (RNF-27, enmienda 6)', () => {
  it('al registrar vuelve a la lista con el mensaje de éxito y la institución nueva', async () => {
    const { enrutador } = mostrar()

    await registrar()

    await waitFor(() => expect(enrutador.state.location.pathname).toBe('/plataforma'))
    expect(await screen.findByText('Institución registrada. Enviamos la invitación al primer administrador.')).toBeInTheDocument()
    expect(await screen.findByText('I.E. Demo Los Andes')).toBeInTheDocument()
    await waitFor(() => expect(enrutador.state.location.state).toBeNull())
  })

  it('si el logotipo falla, la lista muestra el éxito y el aviso del logotipo, sin registrar dos veces', async () => {
    const { api, enrutador } = mostrar({ [`PUT /plataforma/instituciones/${ID}/logotipo`]: () => problema(422, 'logotipo_dimensiones_invalidas') })

    await registrar(true)

    await waitFor(() => expect(enrutador.state.location.pathname).toBe('/plataforma'))
    expect(await screen.findByText('Institución registrada. Enviamos la invitación al primer administrador.')).toBeInTheDocument()
    expect(screen.getByRole('alert')).toHaveTextContent('no se pudo subir el logotipo')
    expect(screen.getByRole('alert')).toHaveTextContent('1024 × 1024')
    expect(api.veces('POST /plataforma/instituciones')).toBe(1)
  })
})
