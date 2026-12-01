import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { components } from '../../api/esquema'
import { problema, renderizar, simularApi } from '../../pruebas/ayudas'
import { PantallaDePersonal } from './PantallaDePersonal'

type Personal = components['schemas']['PersonalResumen']

const ID_LUCIA = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b41'
const AREA_SECRETARIA = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5c01'
const AREA_TESORERIA = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5c03'

const LISTAR = 'GET /admin/personal'
const AREAS = 'GET /admin/areas'
const HORARIO = 'GET /admin/horario'
const DIAS = 'GET /admin/dias-inhabiles'
const MODIFICAR = `PUT /admin/personal/${ID_LUCIA}`
const BAJA = `POST /admin/personal/${ID_LUCIA}/baja`

const PERSONAL: Personal[] = [
  { usuarioId: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b40', nombres: 'Jorge Palomino Ccori', rol: 'director', estado: 'activo', segundoFactorActivo: true, esUsted: false },
  { usuarioId: ID_LUCIA, nombres: 'Lucía Ayala Pariona', rol: 'mesa_partes', areaId: AREA_SECRETARIA, areaNombre: 'Secretaría', estado: 'activo', segundoFactorActivo: false, esUsted: false },
  { usuarioId: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b42', nombres: 'Carlos Huamaní Rojas', rol: 'responsable_area', estado: 'invitado', segundoFactorActivo: false, esUsted: false },
  { usuarioId: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b43', nombres: 'Elena Gutiérrez Vila', rol: 'responsable_area', estado: 'de_baja', segundoFactorActivo: false, esUsted: false },
  { usuarioId: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b44', nombres: 'Rosa Mendoza', rol: 'administrador_institucion', estado: 'activo', segundoFactorActivo: true, esUsted: true },
]

const LISTA_DE_AREAS = [
  { id: AREA_SECRETARIA, nombre: 'Secretaría', activa: true },
  { id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5c02', nombre: 'Coordinación académica', activa: true },
  { id: AREA_TESORERIA, nombre: 'Tesorería', activa: true },
  { id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5c04', nombre: 'Archivo antiguo', activa: false },
]

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [LISTAR]: () => Response.json(PERSONAL),
    [AREAS]: () => Response.json(LISTA_DE_AREAS),
    [HORARIO]: () => Response.json({ tramos: [] }),
    [DIAS]: () => Response.json([]),
    [MODIFICAR]: () => Response.json({ ...PERSONAL[1], rol: 'director', areaId: AREA_TESORERIA, areaNombre: 'Tesorería' }),
    [BAJA]: () => new Response(null, { status: 204 }),
    ...respuestas,
  })
  renderizar(<PantallaDePersonal cliente={api.cliente} />, { ruta: '/institucion' })
  return api
}

async function abrirCambio() {
  const usuario = userEvent.setup()
  await usuario.click(await screen.findByRole('button', { name: 'Cambiar el rol o el área de Lucía Ayala Pariona' }))
  return usuario
}

async function abrirBaja() {
  const usuario = userEvent.setup()
  await usuario.click(await screen.findByRole('button', { name: 'Dar de baja a Lucía Ayala Pariona' }))
  return usuario
}

/** T159 (P076, FR-028, FR-029, escenario 12; pantalla 7 y pantalla 33 del lienzo): cambiar rol o área y dar de baja al personal. */
describe('Acciones de la lista de personal', () => {
  it('solo el personal activo que no es administrador de la institución tiene las acciones nuevas', async () => {
    mostrar()
    await screen.findByRole('table')

    for (const accion of ['Cambiar el rol o el área de', 'Dar de baja a']) {
      expect(screen.getByRole('button', { name: `${accion} Jorge Palomino Ccori` })).toBeInTheDocument()
      expect(screen.getByRole('button', { name: `${accion} Lucía Ayala Pariona` })).toBeInTheDocument()
      for (const otro of ['Carlos Huamaní Rojas', 'Elena Gutiérrez Vila', 'Rosa Mendoza']) {
        expect(screen.queryByRole('button', { name: `${accion} ${otro}` })).not.toBeInTheDocument()
      }
    }
  })

  describe('cambiar rol o área', () => {
    it('el diálogo avisa del cierre de sesiones y de la auditoría, y exige la confirmación explícita', async () => {
      mostrar()
      const usuario = await abrirCambio()

      const dialogo = screen.getByRole('dialog', { name: 'Cambiar el rol o el área de Lucía Ayala Pariona' })
      expect(within(dialogo).getByText(/Hoy es Mesa de partes en el área Secretaría/)).toBeInTheDocument()
      expect(within(dialogo).getByText(/Si cambia el rol, se cierran las sesiones abiertas de la persona/)).toBeInTheDocument()
      expect(within(dialogo).getByText(/queda registrada en la auditoría/)).toBeInTheDocument()
      await usuario.selectOptions(within(dialogo).getByLabelText('Rol'), 'Director')
      const guardar = within(dialogo).getByRole('button', { name: 'Guardar cambios' })
      expect(guardar).toBeDisabled()

      await usuario.click(within(dialogo).getByRole('checkbox'))
      expect(guardar).toBeEnabled()
    })

    it('ofrece los roles de personal sin administrador de la institución y solo las áreas activas', async () => {
      mostrar()
      await abrirCambio()

      const roles = within(screen.getByLabelText('Rol')).getAllByRole('option').map((opcion) => opcion.textContent)
      expect(roles).toEqual(['Mesa de partes', 'Responsable de área', 'Director'])
      const areas = within(screen.getByLabelText('Área')).getAllByRole('option').map((opcion) => opcion.textContent)
      expect(areas).toEqual(['Sin área', 'Secretaría', 'Coordinación académica', 'Tesorería'])
    })

    it('sin ningún cambio no se puede guardar', async () => {
      const api = mostrar()
      const usuario = await abrirCambio()

      await usuario.click(screen.getByRole('checkbox'))

      expect(screen.getByRole('button', { name: 'Guardar cambios' })).toBeDisabled()
      expect(api.veces(MODIFICAR)).toBe(0)
    })

    it('envía el rol y el área, cierra el diálogo, actualiza la lista e informa el cierre de sesiones', async () => {
      const api = mostrar()
      const usuario = await abrirCambio()

      await usuario.selectOptions(screen.getByLabelText('Rol'), 'Director')
      await usuario.selectOptions(screen.getByLabelText('Área'), 'Tesorería')
      await usuario.click(screen.getByRole('checkbox'))
      await usuario.click(screen.getByRole('button', { name: 'Guardar cambios' }))

      expect(await screen.findByText(/Rol y área de Lucía Ayala Pariona actualizados\. Sus sesiones abiertas se cerraron/)).toBeInTheDocument()
      expect(screen.getByText(/La acción quedó registrada en la auditoría/)).toBeInTheDocument()
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
      expect(await api.cuerpoDe(MODIFICAR)).toEqual({ rol: 'director', areaId: AREA_TESORERIA })
      await waitFor(() => expect(api.veces(LISTAR)).toBe(2))
    })

    it('si cambia solo el área informa que sus sesiones siguen abiertas', async () => {
      const api = mostrar()
      const usuario = await abrirCambio()

      await usuario.selectOptions(screen.getByLabelText('Área'), 'Tesorería')
      await usuario.click(screen.getByRole('checkbox'))
      await usuario.click(screen.getByRole('button', { name: 'Guardar cambios' }))

      expect(await screen.findByText(/Área de Lucía Ayala Pariona actualizada\. Sus sesiones siguen abiertas/)).toBeInTheDocument()
      expect(await api.cuerpoDe(MODIFICAR)).toEqual({ rol: 'mesa_partes', areaId: AREA_TESORERIA })
    })

    it('sin área, el cuerpo no lleva areaId', async () => {
      const api = mostrar()
      const usuario = await abrirCambio()

      await usuario.selectOptions(screen.getByLabelText('Rol'), 'Director')
      await usuario.selectOptions(screen.getByLabelText('Área'), 'Sin área')
      await usuario.click(screen.getByRole('checkbox'))
      await usuario.click(screen.getByRole('button', { name: 'Guardar cambios' }))

      await waitFor(() => expect(api.veces(MODIFICAR)).toBe(1))
      expect(await api.cuerpoDe(MODIFICAR)).toEqual({ rol: 'director' })
    })

    it('el responsable de área sin área no se envía y el aviso dice qué hacer', async () => {
      const api = mostrar()
      const usuario = await abrirCambio()

      await usuario.selectOptions(screen.getByLabelText('Rol'), 'Responsable de área')
      await usuario.selectOptions(screen.getByLabelText('Área'), 'Sin área')
      await usuario.click(screen.getByRole('checkbox'))
      await usuario.click(screen.getByRole('button', { name: 'Guardar cambios' }))

      const dialogo = screen.getByRole('dialog')
      expect(await within(dialogo).findByRole('alert')).toHaveTextContent('El responsable de área debe tener un área asignada. Elija el área. No se cambió nada.')
      expect(api.veces(MODIFICAR)).toBe(0)
    })

    it('si la API rechaza el cambio, el mensaje queda dentro del diálogo', async () => {
      const usuario = userEvent.setup()
      mostrar({ [MODIFICAR]: () => problema(404, 'no_encontrado') })
      await usuario.click(await screen.findByRole('button', { name: 'Cambiar el rol o el área de Lucía Ayala Pariona' }))

      await usuario.selectOptions(screen.getByLabelText('Rol'), 'Director')
      await usuario.click(screen.getByRole('checkbox'))
      await usuario.click(screen.getByRole('button', { name: 'Guardar cambios' }))

      const dialogo = await screen.findByRole('dialog')
      expect(await within(dialogo).findByRole('alert')).toBeInTheDocument()
    })

    it('Cancelar cierra el diálogo sin llamar a la API', async () => {
      const api = mostrar()
      const usuario = await abrirCambio()

      await usuario.click(screen.getByRole('button', { name: 'Cancelar' }))

      expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
      expect(api.veces(MODIFICAR)).toBe(0)
    })
  })

  describe('dar de baja', () => {
    it('el diálogo explica el alcance, avisa del cierre de sesiones y de la auditoría, y exige la confirmación explícita', async () => {
      mostrar()
      const usuario = await abrirBaja()

      const dialogo = screen.getByRole('dialog', { name: 'Dar de baja a Lucía Ayala Pariona' })
      expect(within(dialogo).getByText(/Ya no podrá iniciar sesión como personal/)).toBeInTheDocument()
      expect(within(dialogo).getByText(/su historial se conserva/i)).toBeInTheDocument()
      expect(within(dialogo).getByText(/Se cierran todas sus sesiones abiertas en este momento/)).toBeInTheDocument()
      expect(within(dialogo).getByText(/no se puede deshacer desde el panel/)).toBeInTheDocument()
      expect(within(dialogo).getByText(/queda registrada en la auditoría/)).toBeInTheDocument()
      const boton = within(dialogo).getByRole('button', { name: 'Dar de baja' })
      expect(boton).toBeDisabled()

      await usuario.click(within(dialogo).getByRole('checkbox'))
      expect(boton).toBeEnabled()
    })

    it('da de baja, cierra el diálogo, actualiza la lista y lo informa', async () => {
      const api = mostrar()
      const usuario = await abrirBaja()

      await usuario.click(screen.getByRole('checkbox'))
      await usuario.click(screen.getByRole('button', { name: 'Dar de baja' }))

      expect(await screen.findByText(/Lucía Ayala Pariona fue dada de baja\. Sus sesiones se cerraron y su historial se conserva/)).toBeInTheDocument()
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
      await waitFor(() => expect(api.veces(BAJA)).toBe(1))
      await waitFor(() => expect(api.veces(LISTAR)).toBe(2))
    })

    it('si la persona ya no existe, el mensaje queda dentro del diálogo', async () => {
      const usuario = userEvent.setup()
      mostrar({ [BAJA]: () => problema(404, 'no_encontrado') })
      await usuario.click(await screen.findByRole('button', { name: 'Dar de baja a Lucía Ayala Pariona' }))

      await usuario.click(screen.getByRole('checkbox'))
      await usuario.click(screen.getByRole('button', { name: 'Dar de baja' }))

      const dialogo = await screen.findByRole('dialog')
      expect(await within(dialogo).findByRole('alert')).toBeInTheDocument()
    })

    it('Cancelar cierra el diálogo sin llamar a la API', async () => {
      const api = mostrar()
      const usuario = await abrirBaja()

      await usuario.click(screen.getByRole('button', { name: 'Cancelar' }))

      expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
      expect(api.veces(BAJA)).toBe(0)
    })
  })
})
