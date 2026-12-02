import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { describe, expect, it } from 'vitest'
import { problema, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeFormularioDeTramite } from './PantallaDeFormularioDeTramite'
import { PantallaDeTramites } from './PantallaDeTramites'

const AREA = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b70'
const ID = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b61'

const TRAMITE = {
  id: ID, nombre: 'Constancia de conducta', descripcion: 'Documento.', costo: '10.00', plazoDiasHabiles: 3, areaId: AREA, areaNombre: 'Secretaría',
  activo: false, version: 1, requisitos: [], ruta: [],
}

/** Muestra las pantallas 49 y 50 en sus rutas reales para recorrer el alta completa (RNF-27, enmienda 6). */
function mostrar(advertencias: unknown[] = []) {
  let creado = false
  const api = simularApi({
    'GET /admin/areas': () => Response.json([{ id: AREA, nombre: 'Secretaría', activa: true }]),
    'GET /admin/horario': () => Response.json({ tramos: [{ diaSemana: 1, horaApertura: '08:00', horaCierre: '13:00' }] }),
    'GET /admin/tramites': () => Response.json({ tramites: creado ? [TRAMITE] : [] }),
    'POST /admin/tramites': () => {
      creado = true
      return Response.json({ tramite: TRAMITE, advertencias }, { status: 201 })
    },
  })
  const enrutador = createMemoryRouter(
    [
      { path: '/institucion/tramites', element: <PantallaDeTramites cliente={api.cliente} rotulo="TUPA" /> },
      { path: '/institucion/tramites/nuevo', element: <PantallaDeFormularioDeTramite cliente={api.cliente} rotulo="TUPA" /> },
    ],
    { initialEntries: ['/institucion/tramites/nuevo'] },
  )
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })}>
      <RouterProvider router={enrutador} />
    </QueryClientProvider>,
  )
  return { api, enrutador }
}

async function crearElTramite() {
  const usuario = userEvent.setup()
  await usuario.type(await screen.findByLabelText('Nombre del trámite'), 'Constancia de conducta')
  await usuario.type(screen.getByLabelText('Descripción', { selector: '#campo-descripcion' }), 'Documento.')
  await usuario.type(screen.getByLabelText('Costo (S/)'), '10')
  await usuario.type(screen.getByLabelText('Plazo (días hábiles)'), '3')
  await usuario.selectOptions(screen.getByLabelText('Área responsable'), AREA)
  const requisito = within(screen.getByRole('group', { name: 'Requisito 1' }))
  await usuario.type(requisito.getByLabelText('Descripción'), 'Copia del DNI del estudiante')
  await usuario.type(requisito.getByLabelText('Documento esperado'), 'Copia del DNI')
  await usuario.selectOptions(screen.getByLabelText('Área del paso 1'), AREA)
  await usuario.click(screen.getByRole('button', { name: 'Guardar trámite' }))
}

describe('flujo de crear un trámite (RNF-27, enmienda 6)', () => {
  it('al crear vuelve a la lista con el mensaje de éxito y el trámite nuevo', async () => {
    const { enrutador } = mostrar()

    await crearElTramite()

    await waitFor(() => expect(enrutador.state.location.pathname).toBe('/institucion/tramites'))
    expect(await screen.findByText('Trámite «Constancia de conducta» creado.')).toBeInTheDocument()
    expect(await screen.findByRole('cell', { name: 'Constancia de conducta' })).toBeInTheDocument()
  })

  it('si el guardado trae la advertencia del DNI, la lista la muestra junto al mensaje de éxito', async () => {
    mostrar([{ codigo: 'requisito_menciona_dni', mensaje: 'Este requisito menciona el DNI.', requisitoIndice: 1 }])

    await crearElTramite()

    expect(await screen.findByText('Trámite «Constancia de conducta» creado.')).toBeInTheDocument()
    expect(screen.getByText(/El requisito 1 menciona el DNI\. Según el Decreto Legislativo 1246/)).toBeInTheDocument()
  })

  it('el mensaje se limpia del historial para que no reaparezca al recargar', async () => {
    const { enrutador } = mostrar()

    await crearElTramite()

    await screen.findByText('Trámite «Constancia de conducta» creado.')
    await waitFor(() => expect(enrutador.state.location.state).toBeNull())
    expect(screen.getByText('Trámite «Constancia de conducta» creado.')).toBeInTheDocument()
  })
})

const EXISTENTE = {
  ...TRAMITE,
  requisitos: [{ texto: 'Solicitud dirigida al director', obligatorio: true, modalidad: 'adjuntar', nombreDocumento: 'Solicitud', condicion: 'siempre' }],
  ruta: [{ areaId: AREA, areaNombre: 'Secretaría', accion: 'revisar_requisitos' }],
}

/** Muestra las pantallas 49 y 50 con un trámite que ya existe, para recorrer la edición (RNF-27 b, enmienda 7). */
function mostrarEdicion(respuestaDelPut: () => Response) {
  const api = simularApi({
    'GET /admin/areas': () => Response.json([{ id: AREA, nombre: 'Secretaría', activa: true }]),
    'GET /admin/horario': () => Response.json({ tramos: [{ diaSemana: 1, horaApertura: '08:00', horaCierre: '13:00' }] }),
    'GET /admin/tramites': () => Response.json({ tramites: [EXISTENTE] }),
    [`GET /admin/tramites/${ID}`]: () => Response.json(EXISTENTE),
    [`PUT /admin/tramites/${ID}`]: respuestaDelPut,
  })
  const enrutador = createMemoryRouter(
    [
      { path: '/institucion/tramites', element: <PantallaDeTramites cliente={api.cliente} rotulo="TUPA" /> },
      { path: '/institucion/tramites/:id', element: <PantallaDeFormularioDeTramite cliente={api.cliente} rotulo="TUPA" tramiteId={ID} /> },
    ],
    { initialEntries: [`/institucion/tramites/${ID}`] },
  )
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })}>
      <RouterProvider router={enrutador} />
    </QueryClientProvider>,
  )
  return { enrutador }
}

async function cambiarElNombreYGuardar() {
  const usuario = userEvent.setup()
  const nombre = await screen.findByLabelText('Nombre del trámite')
  await usuario.clear(nombre)
  await usuario.type(nombre, 'Constancia de buena conducta')
  await usuario.click(screen.getByRole('button', { name: 'Guardar trámite' }))
}

describe('flujo de editar un trámite (regla única al guardar, RNF-27 b, enmienda 7)', () => {
  it('al editar vuelve a la lista con «Trámite «…» actualizado»', async () => {
    const { enrutador } = mostrarEdicion(() =>
      Response.json({ tramite: { ...EXISTENTE, nombre: 'Constancia de buena conducta' }, advertencias: [] }),
    )

    await cambiarElNombreYGuardar()

    await waitFor(() => expect(enrutador.state.location.pathname).toBe('/institucion/tramites'))
    expect(await screen.findByText('Trámite «Constancia de buena conducta» actualizado.')).toBeInTheDocument()
    await waitFor(() => expect(enrutador.state.location.state).toBeNull())
  })

  it('si la edición trae la advertencia del DNI, la lista la muestra junto al mensaje', async () => {
    mostrarEdicion(() =>
      Response.json({
        tramite: EXISTENTE,
        advertencias: [{ codigo: 'requisito_menciona_dni', mensaje: 'Este requisito menciona el DNI.', requisitoIndice: 1 }],
      }),
    )

    await cambiarElNombreYGuardar()

    expect(await screen.findByText('Trámite «Constancia de conducta» actualizado.')).toBeInTheDocument()
    expect(screen.getByText(/El requisito 1 menciona el DNI\. Según el Decreto Legislativo 1246/)).toBeInTheDocument()
  })

  it('si el guardado falla, se queda en el formulario con lo escrito y el mensaje de error', async () => {
    const { enrutador } = mostrarEdicion(() => problema(409, 'tramite_duplicado'))

    await cambiarElNombreYGuardar()

    expect(await screen.findByText(/Elija otro nombre/)).toBeInTheDocument()
    expect(enrutador.state.location.pathname).toBe(`/institucion/tramites/${ID}`)
    expect(screen.getByLabelText('Nombre del trámite')).toHaveValue('Constancia de buena conducta')
  })
})
