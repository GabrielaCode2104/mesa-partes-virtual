import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { ADJUNTO, borrador } from './datosDePrueba'
import { PantallaDeDeclarar } from './PantallaDeDeclarar'

const OBTENER = 'GET /presentaciones/borradores/b1'
const ENVIAR = 'POST /presentaciones/borradores/b1/enviar'
const PRESENTADO = { id: 'e1', numero: '2026-000001', estado: 'en_revision', costo: '0.00', constanciaId: 'c1', debePagar: false }

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}, datos = borrador('apoderado', [ADJUNTO])) {
  const api = simularApi({
    [OBTENER]: () => Response.json(datos),
    [ENVIAR]: () => Response.json(PRESENTADO, { status: 201 }),
    ...respuestas,
  })
  renderizar(<PantallaDeDeclarar cliente={api.cliente} borradorId="b1" />, { ruta: '/presentar/b1/enviar' })
  return api
}

async function declararYEnviar() {
  const usuario = userEvent.setup()
  await usuario.click(await screen.findByRole('checkbox', { name: /Declaro que los datos/ }))
  await usuario.click(screen.getByRole('button', { name: 'Enviar trámite' }))
  return usuario
}

/** Pantalla 40 (T245, FR-207, FR-208, FR-210 a FR-213, FR-261, RNF-16): paso 4 de 4, declarar y enviar. */
describe('PantallaDeDeclarar (pantalla 40)', () => {
  it('es el paso 4 de 4 y resume el trámite, para quién es, la relación y los documentos', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { level: 1, name: 'Revise y envíe su trámite' })).toBeInTheDocument()
    expect(screen.getByText('Paso 4 de 4')).toBeInTheDocument()
    const resumen = screen.getByRole('region', { name: 'Resumen' })
    expect(resumen).toHaveTextContent('Constancia de estudios')
    expect(resumen).toHaveTextContent('Un estudiante que usted representa')
    expect(resumen).toHaveTextContent('Apoderado')
    expect(within(resumen).getByText('solicitud.pdf')).toBeInTheDocument()
    expect(resumen).toHaveTextContent('Gratuito')
  })

  /** Pares etiqueta y valor de la lista del resumen, en el orden en que se ven. */
  function filasDelResumen(): [string, string][] {
    const resumen = screen.getByRole('region', { name: 'Resumen' })
    return [...resumen.querySelectorAll('dt')].map((etiqueta) => [etiqueta.textContent ?? '', etiqueta.nextElementSibling?.textContent ?? ''])
  }

  it('T424: el resumen es una lista de etiqueta y valor con Solicitante, Para, Su relación, Trámite, Documentos, Costo y Plazo', async () => {
    mostrar({ 'GET /auth/sesion': () => Response.json({ estado: 'activa', roles: ['administrado'], nombres: 'María Elena Quispe Huamán' }) })
    await screen.findByText('María Elena Quispe Huamán (usted)')

    expect(filasDelResumen()).toEqual([
      ['Solicitante', 'María Elena Quispe Huamán (usted)'],
      ['Para', 'Un estudiante que usted representa'],
      ['Su relación', 'Apoderado, con carta poder simple'],
      ['Trámite', 'Constancia de estudios'],
      ['Documentos', 'solicitud.pdf'],
      ['Costo', 'Gratuito'],
      ['Plazo', '3 días hábiles desde la presentación'],
    ])
  })

  it('T424: con costo el plazo se cuenta desde el pago', async () => {
    mostrar({}, borrador('madre', [ADJUNTO], '30.00'))
    await screen.findByRole('region', { name: 'Resumen' })

    const filas = new Map(filasDelResumen())
    expect(filas.get('Costo')).toBe('S/ 30.00')
    expect(filas.get('Plazo')).toBe('3 días hábiles desde el pago')
    expect(filas.get('Su relación')).toBe('Madre')
  })

  it('T424: para uno mismo no hay fila de relación ni se habla de representar', async () => {
    mostrar({}, borrador('propio', [ADJUNTO]))
    await screen.findByRole('region', { name: 'Resumen' })

    const filas = new Map(filasDelResumen())
    expect(filas.has('Su relación')).toBe(false)
    expect(filas.get('Para')).toBe('Usted')
  })

  it('T424: la línea «Trámite X · costo» va debajo del título', async () => {
    mostrar()
    const titulo = await screen.findByRole('heading', { level: 1, name: 'Revise y envíe su trámite' })

    const linea = screen.getByText(/Gratuito/, { selector: 'p' })
    expect(within(linea).getByText('Constancia de estudios', { selector: 'strong' })).toBeInTheDocument()
    expect(titulo.compareDocumentPosition(linea) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
  })

  it('T415: en escritorio es el paso 4 de la columna de 45 rem, con «Volver» y «Enviar trámite» al ancho de su texto (RNF-31)', async () => {
    mostrar()
    await screen.findByRole('heading', { level: 1, name: 'Revise y envíe su trámite' })

    expect(document.querySelector('[data-ancho="asistente"]')).toHaveClass('lg:max-w-[45rem]')
    expect(document.querySelector('[data-columna]')).toBeNull()
    const pasos = within(screen.getByRole('list', { name: 'Pasos para presentar el trámite' })).getAllByRole('listitem')
    expect(pasos[3]).toHaveAttribute('aria-current', 'step')
    expect(screen.getByRole('link', { name: 'Volver' })).toHaveAttribute('href', '/presentar/b1/documentos')
    expect(screen.getByRole('button', { name: 'Enviar trámite' })).toHaveClass('lg:w-auto')
    expect(screen.getByRole('checkbox')).toBeInTheDocument()
  })

  it('T415: con costo avisa que el expediente no pasa a revisión hasta que el pago se confirme', async () => {
    mostrar({}, borrador('apoderado', [ADJUNTO], '30.00'))

    expect(await screen.findByText('Después de enviar podrá pagar. Su expediente no pasará a revisión hasta que el pago se confirme.')).toBeInTheDocument()
  })

  it('T415: sin costo no habla de pagar', async () => {
    mostrar()
    await screen.findByRole('heading', { level: 1, name: 'Revise y envíe su trámite' })

    expect(screen.queryByText(/podrá pagar/)).not.toBeInTheDocument()
  })

  it('un nombre de archivo largo se acorta con la extensión y el nombre completo sigue disponible (RNF-29 d)', async () => {
    const nombre = 'partida-de-nacimiento-del-estudiante.pdf'
    mostrar({}, borrador('apoderado', [{ ...ADJUNTO, nombre }]))

    const resumen = await screen.findByRole('region', { name: 'Resumen' })
    expect(within(resumen).getByText('partida-de-naci….pdf')).toBeInTheDocument()
    expect(within(resumen).getByTitle(nombre)).toBeInTheDocument()
  })

  it('sin marcar la declaración avisa con el foco y no envía', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.click(await screen.findByRole('button', { name: 'Enviar trámite' }))

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('Debe aceptar la declaración de veracidad')
    expect(alerta).toHaveFocus()
    expect(api.veces(ENVIAR)).toBe(0)
  })

  it('envía la declaración con una clave de solicitud y muestra el número y la constancia', async () => {
    const api = mostrar()

    await declararYEnviar()

    expect(await screen.findByRole('heading', { level: 1, name: 'Su trámite fue presentado' })).toBeInTheDocument()
    expect(screen.getByText('2026-000001')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ver la constancia de presentación' })).toHaveAttribute('href', '/constancias/c1')
    expect(await api.cuerpoDe(ENVIAR)).toEqual({ declaracionDeVeracidad: true })
    expect(api.solicitudDe(ENVIAR).headers.get('Idempotency-Key')).toMatch(/^[0-9a-f-]{36}$/)
  })

  /** Pares etiqueta y valor de la lista de «Su trámite fue presentado». */
  function filasDelPresentado(): [string, string][] {
    const lista = screen.getByRole('heading', { level: 1, name: 'Su trámite fue presentado' }).closest('section')!
    return [...lista.querySelectorAll('dt')].map((etiqueta) => [etiqueta.textContent ?? '', etiqueta.nextElementSibling?.textContent ?? ''])
  }

  it('T416: es una tarjeta de 45 rem con la lista del expediente, sin partir el número, y la constancia depositada en la casilla', async () => {
    mostrar()

    await declararYEnviar()

    await screen.findByRole('heading', { level: 1, name: 'Su trámite fue presentado' })
    expect(document.querySelector('[data-ancho="asistente"]')).toHaveClass('lg:max-w-[45rem]')
    const filas = filasDelPresentado()
    expect(filas.map(([etiqueta]) => etiqueta)).toEqual(['Número de expediente', 'Trámite', 'Para', 'Fecha y hora', 'Constancia'])
    const valores = new Map(filas)
    expect(valores.get('Número de expediente')).toBe('2026-000001')
    expect(valores.get('Trámite')).toBe('Constancia de estudios')
    expect(valores.get('Para')).toBe('Un estudiante que usted representa')
    expect(valores.get('Fecha y hora')).toMatch(/^\d{2}\/\d{2}\/\d{4}, \d{1,2}:\d{2} [ap]\. m\.$/)
    expect(valores.get('Constancia')).toBe('Depositada en su casilla')
    expect(screen.getByText('2026-000001')).toHaveClass('whitespace-nowrap')
  })

  it('con costo dice qué falta, con el monto y el plazo de archivo', async () => {
    mostrar({ [ENVIAR]: () => Response.json({ ...PRESENTADO, estado: 'pendiente_pago', costo: '15.00', debePagar: true }, { status: 201 }) })

    await declararYEnviar()

    const aviso = await screen.findByRole('status')
    expect(aviso).toHaveTextContent('Falta un paso. Pague S/ 15.00 para que su expediente pase a revisión. Si no paga en 5 días hábiles, se archivará.')
  })

  it('sin costo no dice que falte pagar', async () => {
    mostrar()

    await declararYEnviar()

    await screen.findByRole('heading', { level: 1, name: 'Su trámite fue presentado' })
    expect(screen.queryByRole('status')).not.toBeInTheDocument()
    expect(screen.queryByText(/Falta un paso/)).not.toBeInTheDocument()
  })

  it('con costo ofrece pagar ahora (pantalla 41, T274); sin costo no', async () => {
    mostrar({ [ENVIAR]: () => Response.json({ ...PRESENTADO, estado: 'pendiente_pago', costo: '15.00', debePagar: true }, { status: 201 }) })

    await declararYEnviar()

    expect(await screen.findByRole('link', { name: 'Pagar ahora' })).toHaveAttribute('href', '/expedientes/e1/pagar')
  })

  it('sin costo no ofrece pagar', async () => {
    mostrar()

    await declararYEnviar()

    await screen.findByRole('heading', { level: 1, name: 'Su trámite fue presentado' })
    expect(screen.queryByRole('link', { name: 'Pagar ahora' })).not.toBeInTheDocument()
  })

  /** Los enlaces con aspecto de botón principal (lacre). El secundario lleva contorno en tinta sepia. */
  function enlacesPrincipales(): string[] {
    return screen
      .getAllByRole('link')
      .filter((enlace) => enlace.className.includes('bg-lacre'))
      .map((enlace) => enlace.textContent ?? '')
  }

  it('con costo solo «Pagar ahora» es el botón principal y la constancia y la casilla son enlaces (observación 14, RNF-31 regla 8)', async () => {
    mostrar({ [ENVIAR]: () => Response.json({ ...PRESENTADO, estado: 'pendiente_pago', costo: '15.00', debePagar: true }, { status: 201 }) })

    await declararYEnviar()

    await screen.findByRole('link', { name: 'Pagar ahora' })
    expect(enlacesPrincipales()).toEqual(['Pagar ahora'])
    for (const nombre of ['Ver la constancia de presentación', 'Ir a mi casilla']) {
      const enlace = screen.getByRole('link', { name: nombre })
      expect(enlace.className).not.toContain('bg-lacre')
    }
    // T502: ver la constancia es un botón secundario con contorno; ir a la casilla solo navega.
    expect(screen.getByRole('link', { name: 'Ver la constancia de presentación' }).className).toContain('border-tinta-sepia')
    expect(screen.getByRole('link', { name: 'Ir a mi casilla' }).className).not.toContain('border-tinta-sepia')
    expect(screen.getByRole('link', { name: 'Ir a mi casilla' })).toHaveAttribute('href', '/casilla')
    expect(screen.queryByRole('link', { name: 'Ver el seguimiento' })).not.toBeInTheDocument()
  })

  it('sin costo «Ir a mi casilla» es el único botón principal y lleva a la casilla (observación 14)', async () => {
    mostrar()

    await declararYEnviar()

    await screen.findByRole('heading', { level: 1, name: 'Su trámite fue presentado' })
    expect(enlacesPrincipales()).toEqual(['Ir a mi casilla'])
    expect(screen.getByRole('link', { name: 'Ir a mi casilla' })).toHaveAttribute('href', '/casilla')
    expect(screen.getByRole('link', { name: 'Ver la constancia de presentación' }).className).not.toContain('bg-lacre')
    expect(screen.queryByRole('link', { name: 'Ver el seguimiento' })).not.toBeInTheDocument()
  })

  it('mientras envía deshabilita el botón, así que un doble clic no envía dos veces', async () => {
    let responder: (respuesta: Response) => void = () => undefined
    const api = mostrar({ [ENVIAR]: () => new Promise<Response>((resolver) => (responder = resolver)) })

    const usuario = await declararYEnviar()
    const boton = screen.getByRole('button', { name: 'Enviando…' })
    expect(boton).toBeDisabled()
    await usuario.click(boton)
    responder(Response.json(PRESENTADO, { status: 201 }))

    expect(await screen.findByRole('heading', { name: 'Su trámite fue presentado' })).toBeInTheDocument()
    expect(api.veces(ENVIAR)).toBe(1)
  })

  it('tras un error de red reintenta con la misma clave de solicitud', async () => {
    let intento = 0
    const api = mostrar({
      [ENVIAR]: () => (++intento === 1 ? Promise.reject(new TypeError('Failed to fetch')) : Response.json(PRESENTADO, { status: 200 })),
    })

    const usuario = await declararYEnviar()
    expect(await screen.findByRole('alert')).toHaveTextContent('No pudimos conectarnos')
    await usuario.click(screen.getByRole('button', { name: 'Enviar trámite' }))

    expect(await screen.findByRole('heading', { name: 'Su trámite fue presentado' })).toBeInTheDocument()
    expect(api.solicitudDe(ENVIAR, 1).headers.get('Idempotency-Key')).toBe(api.solicitudDe(ENVIAR, 0).headers.get('Idempotency-Key'))
  })

  it.each([
    ['tramite_no_disponible', 'El trámite ya no está disponible para presentar.'],
    ['horario_requerido', 'La institución aún no tiene un horario de atención'],
    ['institucion_no_disponible', 'Esta institución no está disponible por ahora.'],
  ])('si la API responde %s lo explica con el foco y sin perder lo marcado', async (codigo, mensaje) => {
    mostrar({ [ENVIAR]: () => problema(409, codigo) })

    await declararYEnviar()

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent(mensaje)
    expect(alerta).toHaveFocus()
    expect(screen.getByRole('checkbox', { name: /Declaro que los datos/ })).toBeChecked()
  })

  it('un borrador que ya no existe se informa y ofrece ver la casilla', async () => {
    mostrar({ [OBTENER]: () => problema(404, 'no_encontrado') })

    expect(await screen.findByRole('heading', { name: 'Esta solicitud ya no está disponible' })).toBeInTheDocument()
    await waitFor(() => expect(screen.getByRole('link', { name: 'Ir a mi casilla' })).toHaveAttribute('href', '/casilla'))
  })

  it('volver atrás después de enviar dice que el trámite ya fue presentado con su número y el seguimiento (T371, FR-285)', async () => {
    mostrar({
      [OBTENER]: () =>
        Response.json(
          { type: 'about:blank', title: 'borrador_ya_enviado', status: 409, codigo: 'borrador_ya_enviado', expedienteId: 'e1', numero: '2026-000001' },
          { status: 409, headers: { 'Content-Type': 'application/problem+json' } },
        ),
    })

    expect(await screen.findByRole('heading', { name: 'Este trámite ya fue presentado' })).toBeInTheDocument()
    expect(screen.getByText(/Expediente 2026-000001/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ver el seguimiento' })).toHaveAttribute('href', '/expedientes/e1')
    expect(screen.queryByText('Esta solicitud ya no está disponible')).not.toBeInTheDocument()
  })
})
