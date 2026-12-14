import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { components } from '../../api/esquema'
import { problema, renderizar, simularApi } from '../../pruebas/ayudas'
import { PantallaDePersonal } from './PantallaDePersonal'

type Personal = components['schemas']['PersonalResumen']

const LISTAR = 'GET /admin/personal'
const HORARIO = 'GET /admin/horario'
const DIAS = 'GET /admin/dias-inhabiles'
const ID_LUCIA = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b41'
const RESTABLECER = `POST /admin/personal/${ID_LUCIA}/restablecer-segundo-factor`

const PERSONAL: Personal[] = [
  { usuarioId: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b40', nombres: 'Jorge Palomino Ccori', rol: 'director', areaNombre: 'Dirección', estado: 'activo', segundoFactorActivo: true, esUsted: false },
  { usuarioId: ID_LUCIA, nombres: 'Lucía Ayala Pariona', rol: 'mesa_partes', areaNombre: 'Secretaría', estado: 'activo', segundoFactorActivo: false, esUsted: false },
  { usuarioId: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b42', nombres: 'Carlos Huamaní Rojas', rol: 'responsable_area', areaNombre: 'Coordinación académica', estado: 'invitado', segundoFactorActivo: false, esUsted: false },
  { usuarioId: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b43', nombres: 'Elena Gutiérrez Vila', rol: 'responsable_area', areaNombre: 'Tesorería', estado: 'de_baja', segundoFactorActivo: false, esUsted: false },
  { usuarioId: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b44', nombres: 'Rosa Mendoza', rol: 'administrador_institucion', estado: 'activo', segundoFactorActivo: true, esUsted: true },
]

const HORARIO_DE_LA_INSTITUCION = {
  tramos: [1, 2, 3, 4, 5].map((diaSemana) => ({ diaSemana, horaApertura: '07:30', horaCierre: '13:30' })),
}
const DIAS_INHABILES = [
  { id: 'a', fecha: '2099-12-08', motivo: 'Inmaculada Concepción' },
  { id: 'b', fecha: '2099-12-25', motivo: 'Navidad' },
  { id: 'c', fecha: '2100-01-01', motivo: 'Año Nuevo' },
]

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [LISTAR]: () => Response.json(PERSONAL),
    [HORARIO]: () => Response.json(HORARIO_DE_LA_INSTITUCION),
    [DIAS]: () => Response.json(DIAS_INHABILES),
    [RESTABLECER]: () => new Response(null, { status: 204 }),
    ...respuestas,
  })
  renderizar(<PantallaDePersonal cliente={api.cliente} />, { ruta: '/institucion' })
  return api
}

async function abrirElDialogo() {
  const usuario = userEvent.setup()
  await usuario.click(await screen.findByRole('button', { name: 'Restablecer el segundo factor de Lucía Ayala Pariona' }))
  return usuario
}

/** Pantallas 7 y 25 (T126, FR-023, FR-028, FR-029): personal de la institución y restablecimiento de su segundo factor. */
describe('PantallaDePersonal', () => {
  it('lista al personal en el orden de la API, con su rol, su área y su estado en texto', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { name: 'Personal de la institución' })).toBeInTheDocument()
    const filas = within(await screen.findByRole('table')).getAllByRole('row').slice(1)
    expect(filas.map((fila) => within(fila).getAllByRole('cell')[0]?.textContent)).toEqual([
      'Jorge Palomino Ccori',
      'Lucía Ayala Pariona',
      'Carlos Huamaní Rojas',
      'Elena Gutiérrez Vila',
      'Rosa MendozaUSTED', // el sello «Usted» va junto al nombre de quien consulta (T164)
    ])
    expect(within(filas[1]!).getByText('Mesa de partes')).toBeInTheDocument()
    expect(within(filas[1]!).getByText('Secretaría')).toBeInTheDocument()
    expect(within(filas[2]!).getByText('INVITADO')).toBeInTheDocument()
    expect(within(filas[3]!).getByText('DE BAJA')).toBeInTheDocument()
    expect(within(filas[4]!).getByText('Administrador de la institución')).toBeInTheDocument()
  })

  it('T158: la columna «Segundo factor» muestra activo, pendiente de configurar o sin configurar', async () => {
    mostrar()

    const tabla = await screen.findByRole('table')
    expect(within(tabla).getByRole('columnheader', { name: 'SEGUNDO FACTOR' })).toBeInTheDocument()
    const filas = within(tabla).getAllByRole('row').slice(1)
    const segundoFactor = (fila: number) => within(filas[fila]!).getAllByRole('cell')[4]?.textContent
    expect(segundoFactor(0)).toBe('ACTIVO') // activo con segundo factor
    expect(segundoFactor(1)).toBe('PENDIENTE DE CONFIGURAR') // activo sin segundo factor
    expect(segundoFactor(2)).toBe('SIN CONFIGURAR') // invitado
    expect(segundoFactor(3)).toBe('SIN CONFIGURAR') // de baja
    expect(segundoFactor(4)).toBe('ACTIVO')
  })

  it('ofrece invitar personal y buscar a un administrado', async () => {
    mostrar()

    expect(await screen.findByRole('link', { name: 'Invitar personal' })).toHaveAttribute('href', '/institucion/personal/invitar')
    expect(screen.getByRole('link', { name: 'Restablecer el segundo factor de un administrado' })).toHaveAttribute(
      'href',
      '/institucion/administrados',
    )
  })

  it('solo el personal activo que no es administrador de la institución tiene la acción de restablecer', async () => {
    mostrar()
    await screen.findByRole('table')

    expect(screen.getByRole('button', { name: 'Restablecer el segundo factor de Jorge Palomino Ccori' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Restablecer el segundo factor de Lucía Ayala Pariona' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Carlos Huamaní/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Elena Gutiérrez/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Rosa Mendoza/ })).not.toBeInTheDocument()
  })

  it('el diálogo explica el alcance, avisa de la auditoría y exige la confirmación explícita', async () => {
    mostrar()
    const usuario = await abrirElDialogo()

    expect(screen.getByRole('dialog', { name: 'Restablecer el segundo factor de Lucía Ayala Pariona' })).toBeInTheDocument()
    expect(screen.getByText(/no podrá usar ninguna función hasta hacerlo/)).toBeInTheDocument()
    expect(screen.getByText(/queda registrada en la auditoría/)).toBeInTheDocument()
    const boton = screen.getByRole('button', { name: 'Restablecer segundo factor' })
    expect(boton).toBeDisabled()

    await usuario.click(screen.getByRole('checkbox'))
    expect(boton).toBeEnabled()
  })

  it('restablece con la referencia opcional, cierra el diálogo y confirma en la pantalla', async () => {
    const api = mostrar()
    const usuario = await abrirElDialogo()

    await usuario.type(screen.getByLabelText('Referencia de la solicitud (opcional)'), 'Mensaje del 24/11/2026')
    await usuario.click(screen.getByRole('checkbox'))
    await usuario.click(screen.getByRole('button', { name: 'Restablecer segundo factor' }))

    expect(await screen.findByText(/Segundo factor de Lucía Ayala Pariona restablecido/)).toBeInTheDocument()
    expect(screen.getByText(/La acción quedó registrada en la auditoría/)).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(await api.cuerpoDe(RESTABLECER)).toEqual({ referenciaSolicitud: 'Mensaje del 24/11/2026' })
  })

  it('sin referencia no la envía', async () => {
    const api = mostrar()
    const usuario = await abrirElDialogo()

    await usuario.click(screen.getByRole('checkbox'))
    await usuario.click(screen.getByRole('button', { name: 'Restablecer segundo factor' }))

    await waitFor(() => expect(api.veces(RESTABLECER)).toBe(1))
    expect(await api.cuerpoDe(RESTABLECER)).toEqual({})
  })

  it('si la API no lo permite, el mensaje queda dentro del diálogo y no se pierde', async () => {
    const usuario = userEvent.setup()
    mostrar({ [RESTABLECER]: () => problema(403, 'accion_no_permitida') })
    await usuario.click(await screen.findByRole('button', { name: 'Restablecer el segundo factor de Lucía Ayala Pariona' }))

    await usuario.click(screen.getByRole('checkbox'))
    await usuario.click(screen.getByRole('button', { name: 'Restablecer segundo factor' }))

    const dialogo = await screen.findByRole('dialog')
    expect(await within(dialogo).findByRole('alert')).toHaveTextContent('No tiene permiso para restablecer el segundo factor de esta cuenta. No se cambió nada.')
  })

  it('Cancelar cierra el diálogo sin llamar a la API', async () => {
    const api = mostrar()
    const usuario = await abrirElDialogo()

    await usuario.click(screen.getByRole('button', { name: 'Cancelar' }))

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(api.veces(RESTABLECER)).toBe(0)
  })

  it('resume el horario y los próximos días inhábiles (pantalla 7)', async () => {
    mostrar()

    expect(await screen.findByText('Lunes a viernes: 7:30 a. m. a 1:30 p. m.')).toBeInTheDocument()
    expect(screen.getByText('08/12/2099 · Inmaculada Concepción')).toBeInTheDocument()
    expect(screen.getByText('25/12/2099 · Navidad')).toBeInTheDocument()
    expect(screen.queryByText(/Año Nuevo/)).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Editar horario' })).toHaveAttribute('href', '/institucion/horario')
    expect(screen.getByRole('link', { name: 'Agregar día inhábil' })).toHaveAttribute('href', '/institucion/dias-inhabiles')
  })

  /** P079 (T164, pantalla 7, versión 28): el administrador que consulta figura en la lista, marcado «Usted» y sin acciones. */
  it('la fila de la persona que consulta lleva el sello «Usted» y ninguna acción sobre sí misma', async () => {
    mostrar()
    const filas = within(await screen.findByRole('table')).getAllByRole('row').slice(1)

    const propia = filas[4]!
    expect(within(propia).getByText('USTED')).toBeInTheDocument()
    expect(within(propia).getByText('Rosa Mendoza')).toBeInTheDocument()
    expect(within(propia).queryByRole('button')).not.toBeInTheDocument()
    // Las demás filas no llevan el sello.
    expect(screen.getAllByText('USTED')).toHaveLength(1)
  })

  it('con el administrador como única persona muestra la lista y no el estado vacío', async () => {
    mostrar({ [LISTAR]: () => Response.json([PERSONAL[4]]) })

    const tabla = await screen.findByRole('table')
    expect(within(tabla).getByText('Rosa Mendoza')).toBeInTheDocument()
    expect(within(tabla).getByText('USTED')).toBeInTheDocument()
    expect(screen.queryByText('Aún no hay personal')).not.toBeInTheDocument()
  })

  it('una fila marcada «Usted» no ofrece acciones aunque su rol no sea de administrador', async () => {
    mostrar({ [LISTAR]: () => Response.json([{ ...PERSONAL[1], esUsted: true }]) })

    const tabla = await screen.findByRole('table')
    expect(within(tabla).getByText('USTED')).toBeInTheDocument()
    expect(within(tabla).queryByRole('button')).not.toBeInTheDocument()
  })

  it('sin personal muestra el estado vacío con qué hacer', async () => {
    mostrar({ [LISTAR]: () => Response.json([]) })

    expect(await screen.findByText('Aún no hay personal')).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('si la lista falla, explica qué pasó y permite reintentar', async () => {
    const usuario = userEvent.setup()
    let intentos = 0
    const api = mostrar({
      [LISTAR]: () => (++intentos === 1 ? problema(500, 'error') : Response.json(PERSONAL)),
    })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    await usuario.click(screen.getByRole('button', { name: 'Reintentar' }))

    expect(await screen.findByRole('table')).toBeInTheDocument()
    expect(api.veces(LISTAR)).toBe(2)
  })

  it('sin sesión lleva a iniciar sesión', async () => {
    mostrar({ [LISTAR]: () => problema(401, 'no_autenticado') })

    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent('/ingresar'))
  })

  /** T166 (RNF-14): en escritorio la tabla se ve completa; solo en un celular se desplaza dentro de su caja. */
  describe('escritorio (T421, RNF-31 reglas 11 y 13)', () => {
    async function filasDeLaTabla() {
      return within(await screen.findByRole('table')).getAllByRole('row').slice(1)
    }

    it('los sellos de estado, de segundo factor y «Usted» no se parten en dos líneas', async () => {
      mostrar()
      const tabla = await screen.findByRole('table')

      for (const texto of ['ACTIVO', 'INVITADO', 'DE BAJA', 'PENDIENTE DE CONFIGURAR', 'SIN CONFIGURAR', 'USTED']) {
        const sellos = within(tabla).getAllByText(texto)
        expect(sellos.length).toBeGreaterThan(0)
        for (const sello of sellos) {
          expect(sello).toHaveClass('whitespace-nowrap')
        }
      }
    })

    it('el personal activo tiene «Cambiar rol o área» y «Dar de baja» y no dice «Sin acciones»', async () => {
      mostrar()
      const filas = await filasDeLaTabla()

      for (const indice of [0, 1]) {
        const celdaDeAcciones = within(filas[indice]!).getAllByRole('cell').at(-1) as HTMLElement
        expect(within(celdaDeAcciones).getByRole('button', { name: /^Cambiar el rol o el área de / })).toHaveTextContent('Cambiar rol o área')
        expect(within(celdaDeAcciones).getByRole('button', { name: /^Dar de baja a / })).toHaveTextContent('Dar de baja')
        expect(celdaDeAcciones).not.toHaveTextContent('Sin acciones')
      }
    })

    it('una fila sin acciones dice «Sin acciones» en lugar de dejar la celda vacía', async () => {
      mostrar()
      const filas = await filasDeLaTabla()

      // Invitado, de baja y la persona que consulta (administradora).
      for (const indice of [2, 3, 4]) {
        const celdaDeAcciones = within(filas[indice]!).getAllByRole('cell').at(-1) as HTMLElement
        expect(celdaDeAcciones).toHaveTextContent('Sin acciones')
        expect(within(celdaDeAcciones).queryByRole('button')).not.toBeInTheDocument()
      }
    })

    it('no ofrece «Reenviar invitación» ni «Cancelar invitación» porque el contrato aún no las tiene (enmienda 22)', async () => {
      mostrar()
      await screen.findByRole('table')

      expect(screen.queryByText(/Reenviar invitación/)).not.toBeInTheDocument()
      expect(screen.queryByText(/Cancelar invitación/)).not.toBeInTheDocument()
    })
  })

  describe('tabla en escritorio y en celular', () => {
    it('no fuerza un ancho mínimo fuera del celular (sin barra de desplazamiento a 1280 px)', async () => {
      mostrar()

      const tabla = await screen.findByRole('table')
      const clases = tabla.className.split(/\s+/)
      const anchosMinimos = clases.filter((clase) => /(^|:)min-w-/.test(clase))
      expect(anchosMinimos.length).toBeGreaterThan(0)
      expect(anchosMinimos.every((clase) => clase.startsWith('max-md:'))).toBe(true)
    })

    it('el nombre tiene un ancho propio para no partirse en varias líneas', async () => {
      mostrar()

      const celdaDelNombre = within((await screen.findAllByRole('row'))[1] as HTMLElement).getAllByRole('cell')[0] as HTMLElement
      expect(celdaDelNombre.className).toMatch(/(^|\s)min-w-/)
    })

    it('las acciones de una persona van una debajo de la otra, con holgura', async () => {
      mostrar()

      const accion = await screen.findByRole('button', { name: 'Restablecer el segundo factor de Lucía Ayala Pariona' })
      expect(accion.parentElement?.className).toMatch(/(^|\s)flex-col(\s|$)/)
    })
  })
})
