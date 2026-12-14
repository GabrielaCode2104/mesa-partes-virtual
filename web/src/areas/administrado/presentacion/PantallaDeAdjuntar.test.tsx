import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { ErrorDeApi } from '../../../api/errores'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { ADJUNTO, borrador } from './datosDePrueba'
import { PantallaDeAdjuntar, type SubirArchivo } from './PantallaDeAdjuntar'

const OBTENER = 'GET /presentaciones/borradores/b1'
const QUITAR = 'DELETE /presentaciones/borradores/b1/adjuntos/a1'

function pdf(nombre = 'solicitud.pdf', tamano = 1024) {
  return new File([new Uint8Array(tamano)], nombre, { type: 'application/pdf' })
}

function mostrar(datos: () => object, subir: SubirArchivo = vi.fn(), respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({ [OBTENER]: () => Response.json(datos()), ...respuestas })
  renderizar(<PantallaDeAdjuntar cliente={api.cliente} borradorId="b1" subir={subir} />, { ruta: '/presentar/b1/documentos' })
  return api
}

/** Pantalla 39 (T245, FR-207, FR-209, FR-214, RNF-16): paso 3 de 4, adjuntar los documentos que pide el trámite. */
describe('PantallaDeAdjuntar (pantalla 39)', () => {
  it('es el paso 3 de 4 y pide solo los requisitos de adjuntar, en el orden del trámite', async () => {
    mostrar(() => borrador('apoderado'))

    expect(await screen.findByRole('heading', { level: 1, name: 'Adjunte sus documentos' })).toBeInTheDocument()
    expect(screen.getByText('Paso 3 de 4')).toBeInTheDocument()
    const requisitos = within(screen.getByRole('list', { name: 'Documentos que pide el trámite' })).getAllByRole('listitem')
    expect(requisitos.map((r) => within(r).getByRole('heading').textContent)).toEqual(['Solicitud firmada', 'Carta poder simple'])
  })

  it('T415: en escritorio es el paso 3 de la columna de 45 rem, con «Volver» al paso anterior y «Continuar» al ancho de su texto (RNF-31)', async () => {
    mostrar(() => borrador('apoderado'))
    await screen.findByRole('heading', { level: 1, name: 'Adjunte sus documentos' })

    expect(document.querySelector('[data-ancho="asistente"]')).toHaveClass('lg:max-w-[45rem]')
    const pasos = within(screen.getByRole('list', { name: 'Pasos para presentar el trámite' })).getAllByRole('listitem')
    expect(pasos[2]).toHaveAttribute('aria-current', 'step')
    expect(screen.getByRole('link', { name: 'Volver' })).toHaveAttribute('href', '/tramites/t1/presentar')
    expect(screen.getByRole('button', { name: 'Continuar' })).toHaveClass('lg:w-auto')
  })

  it('con la madre no pide la carta poder', async () => {
    mostrar(() => borrador('madre'))

    await screen.findByRole('heading', { level: 1 })
    expect(screen.queryByText('Carta poder simple')).toBeNull()
  })

  it('un nombre de archivo largo se acorta con la extensión y el nombre completo sigue disponible (RNF-29 d)', async () => {
    const nombre = 'partida-de-nacimiento-del-estudiante.pdf'
    mostrar(() => borrador('madre', [{ ...ADJUNTO, nombre }]))

    const lista = await screen.findByRole('list', { name: 'Documentos que pide el trámite' })
    expect(within(lista).getByText('partida-de-naci….pdf')).toBeInTheDocument()
    expect(within(lista).getByTitle(nombre)).toBeInTheDocument()
    expect(within(lista).getByRole('button', { name: `Quitar ${nombre}` })).toBeInTheDocument()
  })

  it('muestra el progreso de la subida y luego el archivo con el contador de archivos y megabytes', async () => {
    const usuario = userEvent.setup()
    let adjuntos: object[] = []
    let terminar: () => void = () => undefined
    const subir = vi.fn<SubirArchivo>(async (_borrador, _requisito, _archivo, alProgreso) => {
      alProgreso(40)
      await new Promise<void>((resolver) => (terminar = resolver))
      adjuntos = [ADJUNTO]
      return ADJUNTO
    })
    mostrar(() => borrador('madre', adjuntos), subir)

    await usuario.upload(await screen.findByLabelText('Adjuntar Solicitud'), pdf())

    expect(await screen.findByRole('progressbar', { name: 'Subiendo solicitud.pdf' })).toHaveAttribute('aria-valuenow', '40')
    expect(subir).toHaveBeenCalledWith('b1', 'r1', expect.any(File), expect.any(Function))
    terminar()
    expect(await screen.findByText('solicitud.pdf')).toBeInTheDocument()
    expect(screen.getByText('1 de 10 archivos · 1.0 MB de 20 MB')).toBeInTheDocument()
  })

  it('T503: cada zona de adjuntar muestra un botón visible «Seleccionar archivo» ligado a su campo', async () => {
    mostrar(() => borrador('apoderado'))

    await screen.findByRole('heading', { level: 1, name: 'Adjunte sus documentos' })
    const botones = screen.getAllByText('Seleccionar archivo')
    expect(botones).toHaveLength(2)
    for (const boton of botones) {
      expect(boton.className).not.toContain('sr-only')
      expect(boton.className).toContain('min-h-11')
    }
    expect(screen.getByLabelText('Adjuntar Solicitud')).toHaveAttribute('type', 'file')
  })

  it('T503: si la subida falla la barra no muestra 100 % y el error dice la causa', async () => {
    const usuario = userEvent.setup()
    const subir = vi.fn<SubirArchivo>(async (_borrador, _requisito, _archivo, alProgreso) => {
      alProgreso(100) // los bytes salieron, pero el servidor todavía no aceptó el archivo
      throw new ErrorDeApi(415, 'archivo_no_permitido')
    })
    mostrar(() => borrador('madre'), subir)

    await usuario.upload(await screen.findByLabelText('Adjuntar Solicitud'), pdf())

    expect(await screen.findByRole('alert')).toHaveTextContent('El archivo no tiene un formato permitido.')
    expect(screen.getByText('No se pudo subir solicitud.pdf')).toBeInTheDocument()
    const barra = screen.getByRole('progressbar', { name: 'Subiendo solicitud.pdf' })
    expect(barra).not.toHaveAttribute('aria-valuenow', '100')
    expect(screen.queryByText(/100 %/)).toBeNull()
  })

  it('T503: mientras el servidor no responde la barra no pasa de 99 % y con éxito llega a 100 %', async () => {
    const usuario = userEvent.setup()
    let terminar: () => void = () => undefined
    const subir = vi.fn<SubirArchivo>(async (_borrador, _requisito, _archivo, alProgreso) => {
      alProgreso(100)
      await new Promise<void>((resolver) => (terminar = resolver))
      return ADJUNTO
    })
    mostrar(() => borrador('madre'), subir)

    await usuario.upload(await screen.findByLabelText('Adjuntar Solicitud'), pdf())

    expect(await screen.findByRole('progressbar', { name: 'Subiendo solicitud.pdf' })).toHaveAttribute('aria-valuenow', '99')
    terminar()
    await waitFor(() => expect(screen.getByRole('progressbar', { name: 'Subiendo solicitud.pdf' })).toHaveAttribute('aria-valuenow', '100'))
    expect(screen.getByRole('button', { name: 'Continuar' })).toBeInTheDocument()
  })

  it('un formato no permitido muestra el mensaje con el foco', async () => {
    const usuario = userEvent.setup()
    const subir = vi.fn<SubirArchivo>(async () => {
      throw new ErrorDeApi(415, 'archivo_no_permitido')
    })
    mostrar(() => borrador('madre'), subir)

    await usuario.upload(await screen.findByLabelText('Adjuntar Solicitud'), pdf('foto.pdf'))

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('El archivo no tiene un formato permitido.')
    expect(alerta).toHaveFocus()
  })

  it('un archivo de más de 5 MB se rechaza sin subirlo', async () => {
    const usuario = userEvent.setup()
    const subir = vi.fn<SubirArchivo>()
    mostrar(() => borrador('madre'), subir)

    await usuario.upload(await screen.findByLabelText('Adjuntar Solicitud'), pdf('grande.pdf', 5 * 1024 * 1024 + 1))

    expect(await screen.findByRole('alert')).toHaveTextContent('supera los 5 MB')
    expect(subir).not.toHaveBeenCalled()
  })

  it('quitar un documento lo borra en el servidor y lo saca de la lista', async () => {
    const usuario = userEvent.setup()
    let adjuntos: object[] = [ADJUNTO]
    const api = mostrar(() => borrador('madre', adjuntos), vi.fn(), {
      [QUITAR]: () => {
        adjuntos = []
        return new Response(null, { status: 204 })
      },
    })

    await usuario.click(await screen.findByRole('button', { name: 'Quitar solicitud.pdf' }))

    await waitFor(() => expect(screen.queryByText('solicitud.pdf')).toBeNull())
    expect(api.veces(QUITAR)).toBe(1)
  })

  it('no deja continuar hasta adjuntar los obligatorios y luego lleva a la declaración', async () => {
    const usuario = userEvent.setup()
    mostrar(() => borrador('madre', [ADJUNTO]))

    await usuario.click(await screen.findByRole('button', { name: 'Continuar' }))

    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent('/presentar/b1/enviar'))
  })

  it('con un obligatorio sin adjuntar el botón «Continuar» está deshabilitado y lo explica', async () => {
    mostrar(() => borrador('apoderado', [ADJUNTO]))

    expect(await screen.findByRole('button', { name: 'Continuar' })).toBeDisabled()
    expect(screen.getByText('Falta adjuntar «Carta poder simple».')).toBeInTheDocument()
  })

  it('un borrador vencido o ajeno se informa y ofrece volver a los trámites', async () => {
    mostrar(() => ({}), vi.fn(), { [OBTENER]: () => problema(404, 'no_encontrado') })

    expect(await screen.findByRole('heading', { name: 'Esta solicitud ya no está disponible' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ver los trámites' })).toHaveAttribute('href', '/tramites')
  })

  it('volver a los documentos después de enviar dice que el trámite ya fue presentado (T371, FR-285)', async () => {
    mostrar(() => ({}), vi.fn(), {
      [OBTENER]: () =>
        Response.json(
          { type: 'about:blank', title: 'borrador_ya_enviado', status: 409, codigo: 'borrador_ya_enviado', expedienteId: 'e1', numero: '2026-000001' },
          { status: 409, headers: { 'Content-Type': 'application/problem+json' } },
        ),
    })

    expect(await screen.findByRole('heading', { name: 'Este trámite ya fue presentado' })).toBeInTheDocument()
    expect(screen.getByText(/Expediente 2026-000001/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ver el seguimiento' })).toHaveAttribute('href', '/expedientes/e1')
  })
})
