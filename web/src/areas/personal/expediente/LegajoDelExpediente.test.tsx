import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { renderizar, simularApi } from '../../../pruebas/ayudas'
import { ADJUNTO_RESPUESTA, ADJUNTO_SOLICITUD, expedienteDeGestion } from '../datosDePrueba'
import { enlaceDelDocumento } from './comunes'
import { PantallaDeExpedienteDeGestion } from './PantallaDeExpedienteDeGestion'

/** T498 (FR-308, FR-311, FR-325): el legajo del expediente en la pantalla del personal. */
const INTERNO = {
  id: 'ad7',
  rol: 'interno',
  nombre: 'informe-de-secretaria.pdf',
  tipoContenido: 'pdf',
  tamanoBytes: 131_072,
  sha256: 'd'.repeat(64),
  subidoEn: '2026-12-03T15:00:00Z',
  area: 'Secretaría académica',
  subidoPor: 'Rosa Pérez',
}

const LEGAJO = {
  documentosDelAdministrado: [ADJUNTO_SOLICITUD],
  documentosInternos: [INTERNO],
  documentoResultado: ADJUNTO_RESPUESTA,
}

function mostrar(cambios: Record<string, unknown>, subirDocumentoInterno = vi.fn().mockResolvedValue(INTERNO)) {
  const api = simularApi({ 'GET /gestion/expedientes/e1': () => Response.json(expedienteDeGestion(cambios)) })
  renderizar(
    <PantallaDeExpedienteDeGestion
      cliente={api.cliente}
      expedienteId="e1"
      subirRespuesta={vi.fn()}
      subirDocumentoInterno={subirDocumentoInterno}
    />,
    { ruta: '/institucion/expedientes/e1' },
  )
  return subirDocumentoInterno
}

describe('Legajo del expediente (T498)', () => {
  it('agrupa los documentos del administrado, los internos y el resultado', async () => {
    mostrar({ estado: 'para_aprobacion', accionesPermitidas: ['resolver', 'devolver'], legajo: LEGAJO })

    const legajo = within(await screen.findByRole('region', { name: 'Legajo' }))
    const delAdministrado = within(legajo.getByRole('group', { name: 'Documentos del administrado' }))
    expect(delAdministrado.getByText('solicitud.pdf')).toBeInTheDocument()
    const internos = within(legajo.getByRole('group', { name: 'Documentos internos' }))
    expect(internos.getByText('informe-de-secretaria.pdf')).toBeInTheDocument()
    expect(internos.getByText('Secretaría académica · Rosa Pérez')).toBeInTheDocument()
    const resultado = within(legajo.getByRole('group', { name: 'Documento resultado' }))
    expect(resultado.getByText('respuesta.pdf')).toBeInTheDocument()
  })

  it('T526 (FR-339): el documento original reemplazado por una subsanación muestra Reemplazado y el vigente no', async () => {
    const reemplazado = { ...ADJUNTO_SOLICITUD, reemplazado: true }
    const vigente = { ...ADJUNTO_SOLICITUD, id: 'ad9', rol: 'subsanacion', nombre: 'solicitud-firmada.pdf', reemplazado: false }
    mostrar({ estado: 'en_revision', accionesPermitidas: [], legajo: { ...LEGAJO, documentosDelAdministrado: [reemplazado, vigente], documentoResultado: undefined } })

    const delAdministrado = within(await screen.findByRole('group', { name: 'Documentos del administrado' }))
    const filas = delAdministrado.getAllByRole('listitem')
    expect(within(filas[0]!).getByText('Reemplazado')).toBeInTheDocument()
    expect(within(filas[1]!).queryByText('Reemplazado')).not.toBeInTheDocument()
  })

  it('T518: los internos dicen que no se entregan y el documento resultado que es el único que recibe el administrado', async () => {
    mostrar({ estado: 'para_aprobacion', accionesPermitidas: ['resolver', 'devolver'], legajo: LEGAJO })

    const legajo = within(await screen.findByRole('region', { name: 'Legajo' }))
    expect(within(legajo.getByRole('group', { name: 'Documentos internos' })).getByText('No se entregan al administrado.')).toBeInTheDocument()
    expect(
      within(legajo.getByRole('group', { name: 'Documento resultado' })).getByText('Es el único documento que recibe el administrado.'),
    ).toBeInTheDocument()
  })

  it('T518: la zona de documentos internos aclara que lo adjuntado no es el documento resultado', async () => {
    mostrar({ estado: 'en_atencion', accionesPermitidas: ['devolver', 'enviar_a_aprobacion'], legajo: LEGAJO })

    const zona = within(await screen.findByRole('group', { name: 'Adjuntar documento interno' }))
    expect(zona.getByText('Nunca se entrega al administrado y no es el documento resultado.')).toBeInTheDocument()
  })

  it('cada documento se abre con un botón «Descargar» que usa la ruta de gestión y no la del administrado', async () => {
    mostrar({ estado: 'para_aprobacion', accionesPermitidas: ['resolver', 'devolver'], legajo: LEGAJO })

    const legajo = within(await screen.findByRole('region', { name: 'Legajo' }))
    const descarga = legajo.getByRole('link', { name: 'Descargar documento informe-de-secretaria.pdf' })
    expect(descarga).toHaveAttribute('href', enlaceDelDocumento('e1', 'ad7'))
    expect(descarga.getAttribute('href')).toMatch(/\/gestion\/expedientes\/e1\/documentos\/ad7\/contenido$/)
    expect(descarga).toHaveClass('min-h-11') // es un botón, no un enlace subrayado
    expect(descarga).not.toHaveAttribute('target')
    expect(legajo.getAllByRole('link', { name: /^Descargar / })).toHaveLength(3)
  })

  it('«Adjuntar documento interno» aparece con el botón visible «Seleccionar archivo» mientras la oficina tiene el expediente', async () => {
    const subir = mostrar({ estado: 'en_atencion', accionesPermitidas: ['devolver', 'enviar_a_aprobacion'], legajo: LEGAJO, version: 3 })

    const bloque = within(await screen.findByRole('group', { name: 'Adjuntar documento interno' }))
    const seleccionar = bloque.getByRole('button', { name: 'Seleccionar archivo' })
    expect(seleccionar).toBeVisible()

    const archivo = new File([new Uint8Array(1024)], 'oficio.pdf', { type: 'application/pdf' })
    await userEvent.upload(screen.getByLabelText('Documento interno'), archivo)

    await waitFor(() => expect(subir).toHaveBeenCalledWith('e1', archivo, 3))
  })

  it('no ofrece adjuntar cuando la oficina ya no tiene el expediente', async () => {
    mostrar({ estado: 'derivado', accionesPermitidas: [], legajo: LEGAJO })

    await screen.findByRole('region', { name: 'Legajo' })
    expect(screen.queryByRole('group', { name: 'Adjuntar documento interno' })).not.toBeInTheDocument()
  })

  it('no ofrece adjuntar en un expediente resuelto', async () => {
    mostrar({ estado: 'resuelto', accionesPermitidas: ['notificar'], legajo: LEGAJO })

    await screen.findByRole('region', { name: 'Legajo' })
    expect(screen.queryByRole('group', { name: 'Adjuntar documento interno' })).not.toBeInTheDocument()
  })

  it('un archivo que no es PDF, JPG ni PNG se rechaza con su causa y no se envía', async () => {
    const subir = mostrar({ estado: 'en_atencion', accionesPermitidas: ['devolver'], legajo: LEGAJO })

    await screen.findByRole('group', { name: 'Adjuntar documento interno' })
    await userEvent.upload(screen.getByLabelText('Documento interno'), new File(['x'], 'datos.exe', { type: 'application/x-msdownload' }), {
      applyAccept: false,
    })

    expect(await screen.findByText('Solo se permite un archivo PDF, JPG o PNG.')).toBeInTheDocument()
    expect(subir).not.toHaveBeenCalled()
  })

  it('el director ve el legajo completo, también los internos', async () => {
    mostrar({ estado: 'para_aprobacion', accionesPermitidas: ['resolver', 'devolver'], legajo: LEGAJO })

    const legajo = within(await screen.findByRole('region', { name: 'Legajo' }))
    expect(legajo.getByText('informe-de-secretaria.pdf')).toBeInTheDocument()
    expect(legajo.getByText('solicitud.pdf')).toBeInTheDocument()
  })
})
