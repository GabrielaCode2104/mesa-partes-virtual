import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { cuenta, elemento, pagina, type RolDelPersonal } from '../datosDePrueba'
import { PantallaDeBandeja } from './PantallaDeBandeja'

const CUENTA = 'GET /cuenta'
const BANDEJA = 'GET /gestion/bandeja'
const ALERTAS = 'GET /gestion/alertas'

const SIN_ALERTAS = { porVencer: 0, vencidos: 0 }

function mostrar(rol: RolDelPersonal, respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [CUENTA]: () => Response.json(cuenta(rol)),
    [BANDEJA]: () => Response.json(pagina([elemento('2026-000007')])),
    [ALERTAS]: () => Response.json(SIN_ALERTAS),
    ...respuestas,
  })
  renderizar(<PantallaDeBandeja cliente={api.cliente} />, { ruta: '/institucion/bandeja' })
  return api
}

/** La vista que pidió la llamada indicada a la bandeja (`?vista=`). */
function vistaPedida(api: ReturnType<typeof simularApi>, indice = 0) {
  return new URL(api.solicitudDe(BANDEJA, indice).url).searchParams.get('vista')
}

/** Filas de datos de la tabla de expedientes, con el texto de cada celda. */
function filas() {
  return within(screen.getByRole('table'))
    .getAllByRole('row')
    .slice(1)
    .map((fila) => within(fila).getAllByRole('cell').map((celda) => celda.textContent))
}

const OBSERVADO_VIGENTE = elemento('2026-000118', {
  id: 'e118',
  estado: 'observado',
  version: 3,
  venceEn: undefined,
  subsanarHasta: '2026-12-09T16:20:00Z',
  subsanacionVencida: false,
})
const OBSERVADO_VENCIDO = elemento('2026-000102', {
  id: 'e102',
  estado: 'observado',
  version: 5,
  venceEn: undefined,
  subsanarHasta: '2026-12-03T16:20:00Z',
  subsanacionVencida: true,
})

/** Pantallas 52, 53 y 54 (T291, FR-237, FR-256): bandeja de mesa de partes, del responsable de área y de dirección. */
describe('PantallaDeBandeja (pantallas 52 a 54)', () => {
  it('mientras carga avisa con un estado ocupado', () => {
    mostrar('mesa_partes', { [BANDEJA]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true')
  })

  describe('escritorio (T422, RNF-31 reglas 10, 11 y 13)', () => {
    it('el número de expediente y los sellos del plazo no se parten en dos líneas', async () => {
      mostrar('mesa_partes', {
        [BANDEJA]: () =>
          Response.json(pagina([elemento('2026-000001'), elemento('2026-000002', { porVencer: true }), elemento('2026-000003', { vencido: true })])),
      })

      const tabla = await screen.findByRole('table')
      for (const numero of ['2026-000001', '2026-000002', '2026-000003']) {
        expect(within(tabla).getByRole('link', { name: numero })).toHaveClass('whitespace-nowrap')
      }
      for (const texto of ['A tiempo', 'Por vencer', 'Vencido']) {
        expect(within(tabla).getByText(texto)).toHaveClass('whitespace-nowrap')
      }
    })

    it('T425: cada fila lleva el enlace «Abrir» al expediente y ya no dice «Sin acciones»', async () => {
      mostrar('mesa_partes', {
        [BANDEJA]: () => Response.json(pagina([elemento('2026-000007'), OBSERVADO_VENCIDO])),
      })

      await screen.findByRole('table')
      expect(screen.getByRole('link', { name: 'Abrir expediente 2026-000007' })).toHaveAttribute('href', '/institucion/expedientes/id-2026-000007')
      expect(screen.getByRole('link', { name: 'Abrir expediente 2026-000102' })).toHaveAttribute('href', '/institucion/expedientes/e102')
      expect(filas().map((celdas) => celdas.at(-1))).toEqual(['Abrir expediente', 'Abrir expedienteArchivar como no presentado'])
      expect(screen.queryByText('Sin acciones')).not.toBeInTheDocument()
    })

    it('T524 (FR-338): el nombre accesible de cada enlace de la fila empieza con su texto visible y agrega el número', async () => {
      const usuario = userEvent.setup()
      mostrar('director', {
        [BANDEJA]: () => Response.json(pagina([elemento('2026-000007', { estado: 'para_aprobacion', version: 4 })])),
      })

      await screen.findByRole('table')
      const revisar = screen.getByText('Revisar y firmar expediente')
      expect(revisar).toHaveAccessibleName('Revisar y firmar expediente 2026-000007')

      await usuario.click(screen.getByRole('tab', { name: 'Recibidos' }))
      const abrir = await screen.findByText('Abrir expediente')
      expect(abrir).toHaveAccessibleName('Abrir expediente 2026-000007')
      for (const enlace of within(screen.getByRole('table')).getAllByRole('link')) {
        expect(enlace.getAttribute('aria-label') ?? enlace.textContent ?? '').toContain((enlace.textContent ?? '').trim())
      }
    })

    it('T299: en «Para aprobación y firma» cada fila lleva «Revisar y firmar», que abre la pantalla 58, en lugar de «Abrir»', async () => {
      const usuario = userEvent.setup()
      mostrar('director', {
        [BANDEJA]: () => Response.json(pagina([elemento('2026-000007', { estado: 'para_aprobacion', version: 4 })])),
      })

      const revisar = await screen.findByRole('link', { name: 'Revisar y firmar expediente 2026-000007' })
      expect(revisar).toHaveAttribute('href', '/institucion/expedientes/id-2026-000007/resolver')
      expect(filas().map((celdas) => celdas.at(-1))).toEqual(['Revisar y firmar expediente'])
      expect(screen.getByRole('link', { name: '2026-000007' })).toHaveAttribute('href', '/institucion/expedientes/id-2026-000007')

      // En las otras vistas del director la fila sigue llevando «Abrir».
      await usuario.click(screen.getByRole('tab', { name: 'Recibidos' }))

      expect(await screen.findByRole('link', { name: 'Abrir expediente 2026-000007' })).toBeInTheDocument()
      expect(screen.queryByRole('link', { name: 'Revisar y firmar expediente 2026-000007' })).not.toBeInTheDocument()
    })

    it('T425: en las bandejas que no archivan cada fila solo lleva «Abrir»', async () => {
      mostrar('responsable_area', {
        [BANDEJA]: () => Response.json(pagina([elemento('2026-000007', { estado: 'derivado' }), elemento('2026-000008', { estado: 'derivado' })])),
      })

      await screen.findByRole('table')
      expect(filas().map((celdas) => celdas.at(-1))).toEqual(['Abrir expediente', 'Abrir expediente'])
      expect(screen.queryByText('Sin acciones')).not.toBeInTheDocument()
    })

    it('las tarjetas de resumen de mesa de partes llevan la etiqueta arriba y el valor abajo', async () => {
      mostrar('mesa_partes', {
        [BANDEJA]: () => Response.json(pagina([elemento('2026-000007')], { resumen: { enRevision: 12, porVencer: 3, vencidos: 1, observados: 4 } })),
      })

      const resumen = await screen.findByRole('region', { name: 'Resumen de la bandeja' })
      const tarjetas = [...resumen.querySelectorAll('dl > div')]
      expect(tarjetas.map((tarjeta) => [tarjeta.firstElementChild?.textContent, tarjeta.lastElementChild?.textContent])).toEqual([
        ['En revisión', '12'],
        ['Por vencer', '3'],
        ['Vencidos', '1'],
        ['Observados', '4'],
      ])
      for (const tarjeta of tarjetas) {
        expect(tarjeta.firstElementChild?.tagName).toBe('DT')
        expect(tarjeta.lastElementChild?.tagName).toBe('DD')
      }
    })

    it('sin resumen o en las bandejas que no lo traen no hay tarjetas', async () => {
      mostrar('mesa_partes', { [BANDEJA]: () => Response.json({ ...pagina([elemento('2026-000007')]), resumen: null }) })
      await screen.findByRole('table')
      expect(screen.queryByRole('region', { name: 'Resumen de la bandeja' })).not.toBeInTheDocument()
    })

    it('el responsable de área no ve tarjetas de resumen', async () => {
      mostrar('responsable_area', { [BANDEJA]: () => Response.json(pagina([elemento('2026-000007', { estado: 'derivado' })])) })
      await screen.findByRole('table')
      expect(screen.queryByRole('region', { name: 'Resumen de la bandeja' })).not.toBeInTheDocument()
    })

    it('no ofrece la pestaña «En trámite» porque el contrato aún no tiene esa vista (enmienda 22)', async () => {
      mostrar('mesa_partes')
      await screen.findByRole('tab', { name: /^En revisión/ })
      expect(screen.queryByRole('tab', { name: /En trámite/ })).not.toBeInTheDocument()
    })
  })

  it('mesa de partes empieza en «En revisión» y pide esa vista', async () => {
    const api = mostrar('mesa_partes')

    expect(await screen.findByRole('heading', { level: 1, name: 'Bandeja de mesa de partes' })).toBeInTheDocument()
    expect(await screen.findByRole('tab', { name: 'En revisión (1)' })).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('tab', { name: 'Observados (0)' })).toHaveAttribute('aria-selected', 'false')
    await waitFor(() => expect(api.veces(BANDEJA)).toBe(1))
    expect(vistaPedida(api)).toBe('en_revision')
  })

  it('una respuesta como la real, con el resumen y los campos ausentes en null, se muestra sin error y sin conteos (T396)', async () => {
    mostrar('mesa_partes', {
      [BANDEJA]: () =>
        Response.json({
          elementos: [elemento('2026-000007', { subsanarHasta: null, subsanacionVencida: null, indicacion: null, beneficiario: null, presentadoEn: null })],
          total: 1,
          pagina: 1,
          resumen: null,
        }),
    })

    expect(await screen.findByRole('link', { name: '2026-000007' })).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: 'En revisión' })).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('tab', { name: 'Observados' })).toBeInTheDocument()
    expect(filas()[0]?.slice(2, 5)).toEqual(['—', '—', '07/12/2026'])
  })

  it('las pestañas muestran los conteos del resumen de la API', async () => {
    mostrar('mesa_partes', {
      [BANDEJA]: () =>
        Response.json(pagina([elemento('2026-000007')], { resumen: { enRevision: 12, porVencer: 3, vencidos: 1, observados: 4 } })),
    })

    expect(await screen.findByRole('tab', { name: 'En revisión (12)' })).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: 'Observados (4)' })).toBeInTheDocument()
  })

  it('lista cada expediente con su número enlazado, el trámite, el estudiante y las fechas, en el orden de la API', async () => {
    mostrar('mesa_partes', {
      [BANDEJA]: () => Response.json(pagina([elemento('2026-000007'), elemento('2026-000009', { tramite: 'Certificado de estudios', beneficiario: undefined })])),
    })

    expect(await screen.findByRole('link', { name: '2026-000007' })).toHaveAttribute('href', '/institucion/expedientes/id-2026-000007')
    expect(filas().map((celdas) => celdas.slice(0, 5))).toEqual([
      ['2026-000007', 'Constancia de estudios', 'Luis Quispe Ramos', '01/12/2026', '07/12/2026'],
      ['2026-000009', 'Certificado de estudios', '—', '01/12/2026', '07/12/2026'],
    ])
  })

  it('el estado del plazo se dice con texto además del color (RNF-23)', async () => {
    mostrar('mesa_partes', {
      [BANDEJA]: () =>
        Response.json(
          pagina([
            elemento('2026-000001'),
            elemento('2026-000002', { porVencer: true }),
            elemento('2026-000003', { vencido: true }),
          ]),
        ),
    })

    await screen.findByRole('table')
    expect(filas().map((celdas) => celdas[5])).toEqual(['A tiempo', 'Por vencer', 'Vencido'])
  })

  it('T436: el responsable de área ve en la región de alertas los totales de /gestion/alertas', async () => {
    const api = mostrar('responsable_area', {
      [BANDEJA]: () => Response.json(pagina([elemento('2026-000007', { estado: 'derivado' })])),
      [ALERTAS]: () => Response.json({ porVencer: 3, vencidos: 1 }),
    })

    const alertas = await screen.findByRole('region', { name: 'Alertas de plazo' })
    expect(within(alertas).getByText('3 por vencer')).toBeInTheDocument()
    expect(within(alertas).getByText('1 vencido')).toBeInTheDocument()
    expect(api.veces(ALERTAS)).toBe(1)
  })

  it('T436: la dirección también ve los totales, y en plural cuando hay varios vencidos', async () => {
    mostrar('director', { [ALERTAS]: () => Response.json({ porVencer: 0, vencidos: 4 }) })

    const alertas = await screen.findByRole('region', { name: 'Alertas de plazo' })
    expect(within(alertas).getByText('4 vencidos')).toBeInTheDocument()
    expect(within(alertas).queryByText(/por vencer/)).not.toBeInTheDocument()
  })

  it('T436: sin alertas lo dice en lugar de mostrar ceros', async () => {
    mostrar('responsable_area', { [BANDEJA]: () => Response.json(pagina([elemento('2026-000007', { estado: 'derivado' })])) })

    const alertas = await screen.findByRole('region', { name: 'Alertas de plazo' })
    expect(within(alertas).getByText('No hay expedientes por vencer ni vencidos.')).toBeInTheDocument()
  })

  it('T436: los totales no dependen de la página visible: un vencido fuera de ella sigue contando', async () => {
    mostrar('responsable_area', {
      // La página visible no trae ningún expediente vencido ni por vencer.
      [BANDEJA]: () => Response.json(pagina([elemento('2026-000007', { estado: 'derivado' })])),
      [ALERTAS]: () => Response.json({ porVencer: 2, vencidos: 5 }),
    })

    const alertas = await screen.findByRole('region', { name: 'Alertas de plazo' })
    expect(within(alertas).getByText('2 por vencer')).toBeInTheDocument()
    expect(within(alertas).getByText('5 vencidos')).toBeInTheDocument()
  })

  it('T436: mesa de partes ya tiene las tarjetas con los conteos, así que no muestra la región ni consulta /gestion/alertas', async () => {
    const api = mostrar('mesa_partes', {
      [BANDEJA]: () => Response.json(pagina([elemento('2026-000007', { vencido: true })], { resumen: { enRevision: 1, porVencer: 0, vencidos: 1, observados: 0 } })),
      [ALERTAS]: () => Response.json({ porVencer: 3, vencidos: 1 }),
    })

    expect(await screen.findByRole('region', { name: 'Resumen de la bandeja' })).toBeInTheDocument()
    await screen.findByRole('table')
    expect(screen.queryByRole('region', { name: 'Alertas de plazo' })).not.toBeInTheDocument()
    expect(api.veces(ALERTAS)).toBe(0)
  })

  it('«Observados» pide esa vista y muestra hasta cuándo puede subsanar cada uno', async () => {
    const usuario = userEvent.setup()
    const api = mostrar('mesa_partes', {
      [BANDEJA]: () => Response.json(pagina([OBSERVADO_VIGENTE, OBSERVADO_VENCIDO])),
    })

    await usuario.click(await screen.findByRole('tab', { name: /^Observados/ }))

    await waitFor(() => expect(api.veces(BANDEJA)).toBe(2))
    expect(vistaPedida(api, 1)).toBe('observados')
    expect(await screen.findByRole('tab', { name: /^Observados/ })).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByText('Subsanar hasta el 09/12/2026 a las 11:20 a. m.')).toBeInTheDocument()
    expect(screen.getByText('Subsanación vencida el 03/12/2026 a las 11:20 a. m.')).toBeInTheDocument()
  })

  it('«Archivar como no presentado» solo se ofrece en las subsanaciones vencidas', async () => {
    const usuario = userEvent.setup()
    mostrar('mesa_partes', { [BANDEJA]: () => Response.json(pagina([OBSERVADO_VIGENTE, OBSERVADO_VENCIDO])) })

    await usuario.click(await screen.findByRole('tab', { name: /^Observados/ }))

    const botones = await screen.findAllByRole('button', { name: /Archivar como no presentado/ })
    expect(botones).toHaveLength(1)
    expect(botones[0]).toHaveAccessibleName('Archivar como no presentado el expediente 2026-000102')
  })

  it('archivar pide el motivo, lo envía con la versión que vio la persona y avisa del resultado', async () => {
    const usuario = userEvent.setup()
    let archivado = false
    const api = mostrar('mesa_partes', {
      [BANDEJA]: () => Response.json(pagina(archivado ? [OBSERVADO_VIGENTE] : [OBSERVADO_VIGENTE, OBSERVADO_VENCIDO])),
      'POST /gestion/expedientes/e102/archivar': () => {
        archivado = true
        return Response.json({ id: 'e102', estado: 'archivado' })
      },
    })
    await usuario.click(await screen.findByRole('tab', { name: /^Observados/ }))

    await usuario.click(await screen.findByRole('button', { name: 'Archivar como no presentado el expediente 2026-000102' }))
    const dialogo = screen.getByRole('dialog', { name: 'Archivar como no presentado' })
    await usuario.type(within(dialogo).getByLabelText('Motivo'), 'No subsanó dentro del plazo.')
    await usuario.click(within(dialogo).getByRole('button', { name: 'Archivar' }))

    expect(await screen.findByText('El expediente 2026-000102 se archivó como no presentado.')).toBeInTheDocument()
    expect(await api.cuerpoDe('POST /gestion/expedientes/e102/archivar')).toEqual({ versionEsperada: 5, motivo: 'No subsanó dentro del plazo.' })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    await waitFor(() => expect(screen.queryByRole('link', { name: '2026-000102' })).not.toBeInTheDocument())
  })

  it('archivar sin motivo no envía nada y deja el foco en el campo con el mensaje (RNF-16)', async () => {
    const usuario = userEvent.setup()
    const api = mostrar('mesa_partes', { [BANDEJA]: () => Response.json(pagina([OBSERVADO_VENCIDO])) })
    await usuario.click(await screen.findByRole('tab', { name: /^Observados/ }))
    await usuario.click(await screen.findByRole('button', { name: /Archivar como no presentado/ }))

    await usuario.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Archivar' }))

    const campo = within(screen.getByRole('dialog')).getByLabelText('Motivo')
    expect(campo).toHaveFocus()
    expect(campo).toHaveAccessibleDescription('Escriba el motivo con al menos 3 letras.')
    expect(api.veces('POST /gestion/expedientes/e102/archivar')).toBe(0)
  })

  it('si otra persona cambió el expediente el diálogo explica qué pasó y sigue abierto', async () => {
    const usuario = userEvent.setup()
    mostrar('mesa_partes', {
      [BANDEJA]: () => Response.json(pagina([OBSERVADO_VENCIDO])),
      'POST /gestion/expedientes/e102/archivar': () => problema(409, 'conflicto_de_estado'),
    })
    await usuario.click(await screen.findByRole('tab', { name: /^Observados/ }))
    await usuario.click(await screen.findByRole('button', { name: /Archivar como no presentado/ }))
    await usuario.type(within(screen.getByRole('dialog')).getByLabelText('Motivo'), 'No subsanó.')

    await usuario.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Archivar' }))

    const alerta = await within(screen.getByRole('dialog')).findByRole('alert')
    expect(alerta).toHaveTextContent('Otra persona cambió este expediente mientras usted lo revisaba.')
  })

  it('una bandeja vacía lo dice según la pestaña', async () => {
    const usuario = userEvent.setup()
    mostrar('mesa_partes', { [BANDEJA]: () => Response.json(pagina([])) })

    expect(await screen.findByText('No hay expedientes en revisión.')).toBeInTheDocument()
    await usuario.click(screen.getByRole('tab', { name: /^Observados/ }))
    expect(await screen.findByText('No hay expedientes observados.')).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('si falla la carga ofrece reintentar y al reintentar vuelve a pedir la bandeja', async () => {
    const usuario = userEvent.setup()
    let fallar = true
    const api = mostrar('mesa_partes', {
      [BANDEJA]: () => (fallar ? problema(500, 'desconocido') : Response.json(pagina([elemento('2026-000007')]))),
    })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    fallar = false
    await usuario.click(screen.getByRole('button', { name: /Reintentar|Intentar de nuevo/ }))

    expect(await screen.findByRole('link', { name: '2026-000007' })).toBeInTheDocument()
    expect(api.veces(BANDEJA)).toBe(2)
  })

  it('con más expedientes que los mostrados ofrece «Ver más» y agrega la página siguiente', async () => {
    const usuario = userEvent.setup()
    const api = mostrar('mesa_partes', {
      [BANDEJA]: (() => {
        let llamada = 0
        return () => {
          llamada += 1
          return Response.json(
            llamada === 1
              ? pagina([elemento('2026-000001'), elemento('2026-000002')], { total: 3, pagina: 1 })
              : pagina([elemento('2026-000003')], { total: 3, pagina: 2 }),
          )
        }
      })(),
    })

    expect(await screen.findByText('Mostrando 2 de 3 expedientes')).toBeInTheDocument()
    await usuario.click(screen.getByRole('button', { name: 'Ver más expedientes' }))

    await waitFor(() => expect(filas()).toHaveLength(3))
    expect(new URL(api.solicitudDe(BANDEJA, 1).url).searchParams.get('pagina')).toBe('2')
    expect(screen.queryByRole('button', { name: 'Ver más expedientes' })).not.toBeInTheDocument()
  })

  it('el responsable de área ve «Recibidos» y «En atención», con la indicación de la derivación y sin archivar', async () => {
    const api = mostrar('responsable_area', {
      [BANDEJA]: () => Response.json(pagina([elemento('2026-000007', { estado: 'derivado', version: 2, indicacion: 'Atender con prioridad.' })])),
    })

    expect(await screen.findByRole('heading', { level: 1, name: 'Bandeja de su área' })).toBeInTheDocument()
    expect(await screen.findByRole('tab', { name: /^Recibidos/ })).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('tab', { name: /^En atención/ })).toBeInTheDocument()
    expect(screen.queryByRole('tab', { name: /^Observados/ })).not.toBeInTheDocument()
    expect(vistaPedida(api)).toBe('derivados')
    expect(screen.getByText('Atender con prioridad.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Archivar/ })).not.toBeInTheDocument()
  })

  it('el director con área ve «Para aprobación y firma», «Recibidos», «En atención» y «Seguimiento» (T402, T500)', async () => {
    const usuario = userEvent.setup()
    const api = mostrar('director', {
      [BANDEJA]: () => Response.json(pagina([elemento('2026-000007', { estado: 'para_aprobacion', version: 4 })])),
    })

    expect(await screen.findByRole('heading', { level: 1, name: 'Bandeja de dirección' })).toBeInTheDocument()
    const pestanas = within(screen.getByRole('tablist', { name: 'Vistas de la bandeja' })).getAllByRole('tab')
    expect(pestanas.map((pestana) => pestana.textContent)).toEqual(['Para aprobación y firma', 'Recibidos', 'En atención', 'Seguimiento'])
    expect(pestanas[0]).toHaveAttribute('aria-selected', 'true')
    await screen.findByRole('link', { name: '2026-000007' })
    expect(vistaPedida(api)).toBe('para_aprobacion')

    await usuario.click(screen.getByRole('tab', { name: 'Recibidos' }))

    await waitFor(() => expect(vistaPedida(api, 1)).toBe('derivados'))
  })

  it('el director sin área ve «Para aprobación y firma» y «Seguimiento» (T500)', async () => {
    const api = mostrar('director', {
      [CUENTA]: () => Response.json({ ...cuenta('director'), areaNombre: null }),
      [BANDEJA]: () => Response.json(pagina([elemento('2026-000007', { estado: 'para_aprobacion', version: 4 })])),
    })

    expect(await screen.findByRole('heading', { level: 1, name: 'Para aprobación y firma' })).toBeInTheDocument()
    expect(await screen.findByRole('link', { name: '2026-000007' })).toBeInTheDocument()
    const pestanas = within(screen.getByRole('tablist', { name: 'Vistas de la bandeja' })).getAllByRole('tab')
    expect(pestanas.map((pestana) => pestana.textContent)).toEqual(['Para aprobación y firma', 'Seguimiento'])
    expect(vistaPedida(api)).toBe('para_aprobacion')
  })

  describe('T500: «Seguimiento» (enmienda 32, FR-315)', () => {
    const EN_OTRA_AREA = elemento('2026-000009', { estado: 'derivado', version: 3, areaActual: 'Tesorería' })

    it('lista de solo lectura los expedientes que pasaron por el área, con «Ahora en» y el estado', async () => {
      const usuario = userEvent.setup()
      const api = mostrar('responsable_area', {
        [BANDEJA]: () => Response.json(pagina([EN_OTRA_AREA])),
      })

      await usuario.click(await screen.findByRole('tab', { name: 'Seguimiento' }))

      await waitFor(() => expect(vistaPedida(api, 1)).toBe('seguimiento'))
      const encabezados = within(screen.getByRole('table')).getAllByRole('columnheader').map((columna) => columna.textContent)
      expect(encabezados).toContain('Ahora en')
      expect(encabezados).toContain('Estado')
      expect(filas()[0]).toContain('Tesorería')
      expect(filas()[0]).toContain('Derivado')
      // Es de solo lectura: ni «Archivar» ni «Notificar» ni «Revisar y firmar»; solo abrir para ver.
      expect(filas().map((celdas) => celdas.at(-1))).toEqual(['Abrir expediente'])
    })

    it('mesa de partes también ve «Seguimiento», entre «Observados» y «Por notificar»', async () => {
      mostrar('mesa_partes')

      await screen.findByRole('tab', { name: 'En revisión (1)' })
      expect(
        within(screen.getByRole('tablist', { name: 'Vistas de la bandeja' }))
          .getAllByRole('tab')
          .map((pestana) => pestana.textContent),
      ).toEqual(['En revisión (1)', 'Observados (0)', 'Seguimiento', 'Por notificar', 'Notificados'])
    })
  })

  describe('T446: «Por notificar» y «Notificados» (enmienda 23, FR-303)', () => {
    const RESUELTO = elemento('2026-000007', { estado: 'resuelto', version: 6 })
    const NOTIFICADO = elemento('2026-000008', { estado: 'notificado', version: 7 })

    function pestanasDeLaBandeja() {
      return within(screen.getByRole('tablist', { name: 'Vistas de la bandeja' }))
        .getAllByRole('tab')
        .map((pestana) => pestana.textContent)
    }

    it('mesa de partes ve las dos pestañas nuevas después de las suyas', async () => {
      mostrar('mesa_partes')

      await screen.findByRole('tab', { name: 'En revisión (1)' })
      expect(pestanasDeLaBandeja()).toEqual(['En revisión (1)', 'Observados (0)', 'Seguimiento', 'Por notificar', 'Notificados'])
    })

    it('el responsable de área solo ve las suyas, porque tras la firma solo mesa de partes notifica (T491, FR-303)', async () => {
      mostrar('responsable_area')

      await screen.findByRole('tab', { name: 'Recibidos' })
      expect(pestanasDeLaBandeja()).toEqual(['Recibidos', 'En atención', 'Seguimiento'])
    })

    it('el director no ve las pestañas nuevas, que la API le niega con sin_permiso', async () => {
      mostrar('director')

      await screen.findByRole('tab', { name: 'Para aprobación y firma' })
      expect(screen.queryByRole('tab', { name: 'Por notificar' })).not.toBeInTheDocument()
      expect(screen.queryByRole('tab', { name: 'Notificados' })).not.toBeInTheDocument()
    })

    it('«Por notificar» pide la vista por_notificar y cada fila lleva «Notificar», que abre la pantalla 59', async () => {
      const usuario = userEvent.setup()
      let vez = 0
      const api = mostrar('mesa_partes', {
        [BANDEJA]: () => Response.json(++vez === 1 ? pagina([elemento('2026-000001')]) : pagina([RESUELTO])),
      })
      await screen.findByRole('link', { name: '2026-000001' })

      await usuario.click(screen.getByRole('tab', { name: 'Por notificar' }))

      const notificar = await screen.findByRole('link', { name: 'Notificar expediente 2026-000007' })
      expect(notificar).toHaveAttribute('href', '/institucion/expedientes/id-2026-000007/notificar')
      expect(notificar).not.toHaveAttribute('target')
      expect(vistaPedida(api, 1)).toBe('por_notificar')
      expect(filas().map((celdas) => celdas.at(-1))).toEqual(['Notificar expediente'])
      expect(screen.getByRole('link', { name: '2026-000007' })).toHaveAttribute('href', '/institucion/expedientes/id-2026-000007')
    })

    it('«Notificados» pide la vista notificados y cada fila lleva «Abrir»', async () => {
      const usuario = userEvent.setup()
      let vez = 0
      const api = mostrar('mesa_partes', {
        [BANDEJA]: () => Response.json(++vez === 1 ? pagina([elemento('2026-000001')]) : pagina([NOTIFICADO])),
      })
      await screen.findByRole('link', { name: '2026-000001' })

      await usuario.click(screen.getByRole('tab', { name: 'Notificados' }))

      expect(await screen.findByRole('link', { name: 'Abrir expediente 2026-000008' })).toHaveAttribute(
        'href',
        '/institucion/expedientes/id-2026-000008',
      )
      expect(vistaPedida(api, 1)).toBe('notificados')
      expect(filas().map((celdas) => celdas.at(-1))).toEqual(['Abrir expediente'])
    })

    it('sin expedientes cada pestaña nueva lo dice', async () => {
      const usuario = userEvent.setup()
      let vez = 0
      mostrar('mesa_partes', {
        [BANDEJA]: () => Response.json(++vez === 1 ? pagina([elemento('2026-000001')]) : pagina([])),
      })
      await screen.findByRole('link', { name: '2026-000001' })

      await usuario.click(screen.getByRole('tab', { name: 'Por notificar' }))
      expect(await screen.findByText('No hay expedientes por notificar.')).toBeInTheDocument()

      await usuario.click(screen.getByRole('tab', { name: 'Notificados' }))
      expect(await screen.findByText('No hay expedientes notificados.')).toBeInTheDocument()
    })
  })

  it('la bandeja y las alertas no piden nada hasta saber el rol de la persona', async () => {
    const api = mostrar('mesa_partes', { [CUENTA]: () => new Promise<Response>(() => undefined) })

    await screen.findByRole('status')
    expect(api.veces(BANDEJA)).toBe(0)
    expect(api.veces(ALERTAS)).toBe(0)
  })
})
