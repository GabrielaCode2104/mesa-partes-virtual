import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeFormularioDeTramite } from './PantallaDeFormularioDeTramite'

const AREAS = 'GET /admin/areas'
const HORARIO = 'GET /admin/horario'
const CREAR = 'POST /admin/tramites'
const AREA = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b70'
const ID = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b61'
const OBTENER = `GET /admin/tramites/${ID}`
const EDITAR = `PUT /admin/tramites/${ID}`

const GUARDADO = {
  tramite: {
    id: ID, nombre: 'Constancia de estudios', descripcion: 'Documento.', costo: '15.00', plazoDiasHabiles: 3, areaId: AREA, areaNombre: 'Secretaría',
    activo: false, version: 1, requisitos: [], ruta: [],
  },
  advertencias: [] as unknown[],
}

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}, tramiteId?: string) {
  const api = simularApi({
    [AREAS]: () => Response.json([{ id: AREA, nombre: 'Secretaría', activa: true }]),
    [HORARIO]: () => Response.json({ tramos: [{ diaSemana: 1, horaApertura: '08:00', horaCierre: '13:00' }] }),
    [CREAR]: () => Response.json(GUARDADO, { status: 201 }),
    ...respuestas,
  })
  renderizar(<PantallaDeFormularioDeTramite cliente={api.cliente} rotulo="TUPA" {...(tramiteId === undefined ? {} : { tramiteId })} />, {
    ruta: '/institucion/tramites/nuevo',
  })
  return api
}

/** Campos del bloque «Requisito N» (enmienda 6): cada requisito es un grupo con su leyenda y etiquetas simples. */
function requisito(numero: number) {
  return within(screen.getByRole('group', { name: `Requisito ${numero}` }))
}

async function llenarLoBasico(usuario: ReturnType<typeof userEvent.setup>) {
  await usuario.type(await screen.findByLabelText('Nombre del trámite'), 'Constancia de estudios')
  await usuario.type(screen.getByLabelText('Descripción', { selector: '#campo-descripcion' }), 'Documento que acredita los estudios.')
  await usuario.type(screen.getByLabelText('Costo (S/)'), '15.00')
  await usuario.type(screen.getByLabelText('Plazo (días hábiles)'), '3')
  await usuario.selectOptions(screen.getByLabelText('Área responsable'), AREA)
  await usuario.type(requisito(1).getByLabelText('Descripción'), 'Partida de nacimiento del estudiante')
  await usuario.type(requisito(1).getByLabelText('Documento esperado'), 'Partida de nacimiento')
  await usuario.selectOptions(screen.getByLabelText('Área del paso 1'), AREA)
}

/** Pantalla 50 (T223, FR-201 a FR-204, FR-260, FR-271, RNF-16): crear o editar un trámite. */
describe('PantallaDeFormularioDeTramite', () => {
  it('crea el trámite con los datos, los requisitos y la ruta tal como los pide el contrato', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await llenarLoBasico(usuario)
    await usuario.click(screen.getByRole('button', { name: 'Guardar trámite' }))

    // RNF-27: al crear vuelve a la lista (el mensaje lo muestra la pantalla 49, ver FlujoDeCrearTramite.test.tsx).
    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent('/institucion/tramites'))
    expect(screen.getByTestId('ruta')).not.toHaveTextContent('/nuevo')
    expect(await api.cuerpoDe(CREAR)).toEqual({
      nombre: 'Constancia de estudios',
      descripcion: 'Documento que acredita los estudios.',
      costo: '15.00',
      plazoDiasHabiles: 3,
      areaId: AREA,
      activo: false,
      requisitos: [{ texto: 'Partida de nacimiento del estudiante', obligatorio: true, modalidad: 'adjuntar', nombreDocumento: 'Partida de nacimiento', condicion: 'siempre' }],
      ruta: [{ areaId: AREA, accion: 'revisar_visto_bueno' }],
    })
  })

  it('cada requisito es un bloque «Requisito N» con etiquetas simples, sin el número en cada una', async () => {
    const usuario = userEvent.setup()
    mostrar()
    await screen.findByLabelText('Nombre del trámite')

    await usuario.click(screen.getByRole('button', { name: 'Agregar requisito' }))

    for (const numero of [1, 2]) {
      const bloque = requisito(numero)
      expect(bloque.getByLabelText('Descripción')).toBeInTheDocument()
      expect(bloque.getByLabelText('Cómo se cumple')).toBeInTheDocument()
      expect(bloque.getByLabelText('Cuándo se pide')).toBeInTheDocument()
      expect(bloque.getByLabelText('Documento esperado')).toBeInTheDocument()
      expect(bloque.getByLabelText('Es obligatorio')).toBeChecked()
    }
    expect(screen.queryByLabelText(/del requisito \d/)).not.toBeInTheDocument()
  })

  it('el plazo tiene su ayuda asociada y la fila de costo y plazo se alinea por abajo (RNF-27)', async () => {
    mostrar()

    const plazo = await screen.findByLabelText('Plazo (días hábiles)')
    expect(plazo).toHaveAccessibleDescription('Se cuentan desde la presentación, o desde el pago si tiene costo.')
    expect(screen.getByLabelText('Costo (S/)')).toHaveAccessibleDescription('Escriba 0 si es gratuito.')
    const fila = screen.getByTestId('fila-costo-y-plazo')
    expect(fila).toContainElement(plazo)
    expect(fila).toHaveClass('items-end')
  })

  it('un requisito sin descripción muestra el error en su bloque y lleva el foco a ese campo', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await llenarLoBasico(usuario)
    await usuario.clear(requisito(1).getByLabelText('Descripción'))

    await usuario.click(screen.getByRole('button', { name: 'Guardar trámite' }))

    expect(await requisito(1).findByText('Escriba el requisito, de hasta 300 caracteres.')).toBeInTheDocument()
    expect(requisito(1).getByLabelText('Descripción')).toHaveFocus()
    expect(api.veces(CREAR)).toBe(0)
  })

  it('con datos incompletos no llama a la API, muestra un error por campo y mueve el foco al primero', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.click(await screen.findByRole('button', { name: 'Guardar trámite' }))

    expect(await screen.findByText('El nombre debe tener entre 3 y 150 caracteres.')).toBeInTheDocument()
    expect(screen.getByLabelText('Nombre del trámite')).toHaveFocus()
    expect(screen.getByLabelText('Nombre del trámite')).toHaveAttribute('aria-invalid', 'true')
    expect(api.veces(CREAR)).toBe(0)
  })

  it('sin requisitos muestra «Agregue al menos un requisito» junto a la lista y no llama a la API', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await llenarLoBasico(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Quitar requisito 1' }))
    await usuario.click(screen.getByRole('button', { name: 'Guardar trámite' }))

    expect(await screen.findByText('Agregue al menos un requisito.')).toBeInTheDocument()
    expect(api.veces(CREAR)).toBe(0)
  })

  it('agrega un requisito condicional «solo si presenta un apoderado» y lo envía con su condición', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await llenarLoBasico(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Agregar requisito' }))
    await usuario.type(requisito(2).getByLabelText('Descripción'), 'Carta poder simple')
    await usuario.type(requisito(2).getByLabelText('Documento esperado'), 'Carta poder simple')
    await usuario.selectOptions(requisito(2).getByLabelText('Cuándo se pide'), 'representante_no_padre_madre')
    await usuario.click(screen.getByRole('button', { name: 'Guardar trámite' }))

    await waitFor(() => expect(api.veces(CREAR)).toBe(1))
    const cuerpo = (await api.cuerpoDe(CREAR)) as { requisitos: { condicion: string }[] }
    expect(cuerpo.requisitos.map((r) => r.condicion)).toEqual(['siempre', 'representante_no_padre_madre'])
  })

  it('un requisito que menciona el DNI muestra la advertencia pero deja guardar', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await llenarLoBasico(usuario)

    await usuario.clear(requisito(1).getByLabelText('Descripción'))
    await usuario.type(requisito(1).getByLabelText('Descripción'), 'Copia del DNI del estudiante')

    expect(await screen.findByText(/Según el Decreto Legislativo 1246 no se debe exigir copia del DNI/)).toBeInTheDocument()
    await usuario.click(screen.getByRole('button', { name: 'Guardar trámite' }))
    await waitFor(() => expect(api.veces(CREAR)).toBe(1))
  })

  it('al editar con advertencias vuelve a la lista, que es la que las muestra (regla única al guardar, enmienda 7)', async () => {
    const usuario = userEvent.setup()
    mostrar(
      {
        [OBTENER]: () =>
          Response.json({
            ...GUARDADO.tramite,
            requisitos: [{ id: 'r1', texto: 'Copia del DNI', obligatorio: true, modalidad: 'adjuntar', nombreDocumento: 'DNI', condicion: 'siempre' }],
            ruta: [{ areaId: AREA, areaNombre: 'Secretaría', accion: 'revisar_visto_bueno' }],
          }),
        [EDITAR]: () =>
          Response.json({ ...GUARDADO, advertencias: [{ codigo: 'requisito_menciona_dni', mensaje: 'Este requisito menciona el DNI.', requisitoIndice: 1 }] }),
      },
      ID,
    )
    await screen.findByDisplayValue('Constancia de estudios')

    await usuario.click(screen.getByRole('button', { name: 'Guardar trámite' }))

    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent(/^\/institucion\/tramites$/))
  })

  it('un nombre repetido responde con un mensaje junto al nombre', async () => {
    const usuario = userEvent.setup()
    mostrar({ [CREAR]: () => problema(409, 'tramite_duplicado') })
    await llenarLoBasico(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Guardar trámite' }))

    expect(await screen.findByText('Ya existe un trámite con ese nombre en la institución. Elija otro nombre.')).toBeInTheDocument()
  })

  it('T504: un 422 validacion con errores por campo marca cada campo con su mensaje y lleva el foco al primero', async () => {
    const usuario = userEvent.setup()
    const cuerpo = {
      type: 'about:blank',
      title: 'validacion',
      status: 422,
      codigo: 'validacion',
      errores: [
        { campo: 'plazoDiasHabiles', codigo: 'plazo_invalido' },
        { campo: 'costo', codigo: 'monto_negativo' },
      ],
    }
    mostrar({ [CREAR]: () => new Response(JSON.stringify(cuerpo), { status: 422, headers: { 'Content-Type': 'application/problem+json' } }) })
    await llenarLoBasico(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Guardar trámite' }))

    const plazo = await screen.findByLabelText('Plazo (días hábiles)')
    await waitFor(() => expect(plazo).toHaveAttribute('aria-invalid', 'true'))
    expect(plazo).toHaveFocus()
    expect(screen.getByLabelText('Costo (S/)')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByText('El plazo no es válido. Escriba un número entero de días hábiles mayor que cero.')).toBeInTheDocument()
    expect(screen.getByText('El costo no puede ser negativo. Escriba un costo de cero o más.')).toBeInTheDocument()
    expect(screen.queryByText(/Algunos datos no son válidos/)).toBeNull()
  })

  it('sin horario avisa que el trámite se guardará inactivo y cómo configurarlo', async () => {
    mostrar({ [HORARIO]: () => Response.json({ tramos: [] }) })

    expect(await screen.findByText(/no podrá activar este trámite hasta configurar el horario/i)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Configurar el horario de atención' })).toHaveAttribute('href', '/institucion/horario')
    expect(screen.getByLabelText('Activar al guardar')).toBeDisabled()
  })

  it('mientras guarda deshabilita el botón y lo dice', async () => {
    const usuario = userEvent.setup()
    mostrar({ [CREAR]: () => new Promise<Response>(() => undefined) })
    await llenarLoBasico(usuario)

    await usuario.click(screen.getByRole('button', { name: 'Guardar trámite' }))

    await waitFor(() => expect(screen.getByRole('button', { name: 'Guardando…' })).toBeDisabled())
  })

  it('al editar carga el trámite y guarda con PUT', async () => {
    const usuario = userEvent.setup()
    const api = mostrar(
      {
        [OBTENER]: () =>
          Response.json({
            ...GUARDADO.tramite,
            requisitos: [{ id: 'r1', texto: 'Partida', obligatorio: true, modalidad: 'adjuntar', nombreDocumento: 'Partida', condicion: 'siempre' }],
            ruta: [{ areaId: AREA, areaNombre: 'Secretaría', accion: 'revisar_visto_bueno' }],
          }),
        [EDITAR]: () => Response.json(GUARDADO),
      },
      ID,
    )

    expect(await screen.findByDisplayValue('Constancia de estudios')).toBeInTheDocument()
    await usuario.click(screen.getByRole('button', { name: 'Guardar trámite' }))

    await waitFor(() => expect(api.veces(EDITAR)).toBe(1))
    expect(api.veces(CREAR)).toBe(0)
  })
})
