/*
 * Consultas de la presentación del trámite y de los expedientes del administrado (T255, T256; FR-207 a FR-215, FR-244). Los tipos
 * salen de `esquema-modulo2.d.ts`. La subida de documentos usa `XMLHttpRequest` para informar el progreso (el `fetch` del navegador
 * no lo informa al enviar), con la misma protección CSRF y los mismos errores que el cliente de la API.
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { clienteDeApi, RUTA_BASE_DE_LA_API, resolver } from './cliente'
import { aErrorDeApi, errorSinConexion } from './errores'
import type { components } from './esquema-modulo2'
import { sinNulos } from './sinNulos'

export type Borrador = components['schemas']['Borrador']
export type CrearBorrador = components['schemas']['CrearBorrador']
export type AdjuntoDeBorrador = components['schemas']['Adjunto']
export type ExpedientePresentado = components['schemas']['ExpedientePresentado']
export type ExpedienteResumen = components['schemas']['ExpedienteResumen']
export type Constancia = components['schemas']['Constancia']

type ClienteDeLaApi = typeof clienteDeApi

export const claveDelBorrador = (borradorId: string) => ['presentacion', 'borrador', borradorId] as const
export const CLAVE_DE_MIS_EXPEDIENTES = ['expedientes'] as const

/** Borrador del solicitante; uno ajeno, vencido o de otra institución responde 404. */
export function useBorrador(borradorId: string, cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: claveDelBorrador(borradorId),
    queryFn: () => resolver(cliente.GET('/presentaciones/borradores/{borradorId}', { params: { path: { borradorId } } })),
  })
}

/** Sube un documento de un requisito e informa el porcentaje enviado; falla con un `ErrorDeApi`. */
export type SubirArchivo = (
  borradorId: string,
  requisitoId: string,
  archivo: File,
  alProgreso: (porcentaje: number) => void,
) => Promise<AdjuntoDeBorrador>

/** Subida de un formulario con `XMLHttpRequest` al mismo origen: la cookie de sesión viaja sola y se agrega `X-Requested-With`. */
function subirFormulario(ruta: string, formulario: FormData, alProgreso: (porcentaje: number) => void): Promise<AdjuntoDeBorrador> {
  return new Promise((resolver_, rechazar) => {
    const solicitud = new XMLHttpRequest()
    solicitud.open('POST', `${RUTA_BASE_DE_LA_API}${ruta}`)
    solicitud.setRequestHeader('X-Requested-With', 'mpv')
    solicitud.upload.onprogress = (evento) => {
      if (evento.lengthComputable) {
        alProgreso(Math.round((evento.loaded / evento.total) * 100))
      }
    }
    solicitud.onerror = () => rechazar(errorSinConexion())
    solicitud.onload = () => {
      let cuerpo: unknown
      try {
        cuerpo = solicitud.responseText === '' ? undefined : JSON.parse(solicitud.responseText)
      } catch {
        cuerpo = undefined
      }
      if (solicitud.status >= 200 && solicitud.status < 300) {
        resolver_(cuerpo as AdjuntoDeBorrador)
        return
      }
      const espera = solicitud.getResponseHeader('Retry-After')
      rechazar(aErrorDeApi(new Response(null, { status: solicitud.status, headers: espera === null ? {} : { 'Retry-After': espera } }), cuerpo))
    }
    solicitud.send(formulario)
  })
}

/** Subida real de un documento de un requisito del borrador. */
export const subirConProgreso: SubirArchivo = (borradorId, requisitoId, archivo, alProgreso) => {
  const formulario = new FormData()
  formulario.append('archivo', archivo)
  formulario.append('requisitoId', requisitoId)
  return subirFormulario(`/presentaciones/borradores/${encodeURIComponent(borradorId)}/adjuntos`, formulario, alProgreso)
}

/** Sube un documento corregido de la subsanación e informa el porcentaje enviado; falla con un `ErrorDeApi` (T293, FR-215). */
export type SubirSubsanacion = (
  expedienteId: string,
  archivo: File,
  alProgreso: (porcentaje: number) => void,
  requisitoId: string | undefined,
) => Promise<AdjuntoDeBorrador>

/** Subida real de un documento corregido de la subsanación, para el requisito observado que corrige (enmienda 19, FR-292). */
export const subirSubsanacionConProgreso: SubirSubsanacion = (expedienteId, archivo, alProgreso, requisitoId) => {
  const formulario = new FormData()
  formulario.append('archivo', archivo)
  if (requisitoId !== undefined) {
    formulario.append('requisitoId', requisitoId)
  }
  return subirFormulario(`/expedientes/${encodeURIComponent(expedienteId)}/adjuntos`, formulario, alProgreso)
}

/** Envía la subsanación: los documentos ya subidos y un comentario opcional; el expediente vuelve a revisión (FR-215, FR-231). */
export function useSubsanar(cliente: ClienteDeLaApi = clienteDeApi) {
  const consultas = useQueryClient()
  return useMutation({
    mutationFn: (entrada: { expedienteId: string; adjuntoIds: string[]; comentario?: string }) =>
      resolver(
        cliente.POST('/expedientes/{expedienteId}/subsanar', {
          params: { path: { expedienteId: entrada.expedienteId } },
          body: { adjuntoIds: entrada.adjuntoIds, ...(entrada.comentario === undefined ? {} : { comentario: entrada.comentario }) },
        }),
      ),
    onSuccess: () => consultas.invalidateQueries({ queryKey: CLAVE_DE_MIS_EXPEDIENTES }),
  })
}

/** Mis expedientes, del más reciente al más antiguo (primera página). */
export function useMisExpedientes(cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: CLAVE_DE_MIS_EXPEDIENTES,
    queryFn: () => resolver(cliente.GET('/expedientes', { params: { query: {} } })),
    retry: false,
  })
}

/** Seguimiento de un expediente del solicitante; uno ajeno responde 404. */
export function useMiExpediente(expedienteId: string, cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: [...CLAVE_DE_MIS_EXPEDIENTES, expedienteId],
    queryFn: async () => sinNulos(await resolver(cliente.GET('/expedientes/{expedienteId}', { params: { path: { expedienteId } } }))),
  })
}

export function useConstanciasDelExpediente(expedienteId: string, cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: [...CLAVE_DE_MIS_EXPEDIENTES, expedienteId, 'constancias'],
    queryFn: async () =>
      (await resolver(cliente.GET('/expedientes/{expedienteId}/constancias', { params: { path: { expedienteId } } }))).constancias,
  })
}

/** Constancias de todos los expedientes del titular, de la más reciente a la más antigua (pestaña Documentos, T366, FR-280). */
export function useMisConstancias(cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: [...CLAVE_DE_MIS_EXPEDIENTES, 'constancias'],
    queryFn: async () => (await resolver(cliente.GET('/casilla/constancias'))).constancias,
    retry: false,
  })
}

export function useConstancia(constanciaId: string, cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: ['constancias', constanciaId],
    queryFn: () => resolver(cliente.GET('/constancias/{constanciaId}', { params: { path: { constanciaId } } })),
  })
}

/** Estado del expediente en lenguaje simple (FR-215), para el sello de la casilla y del seguimiento. */
export function textoDelEstado(estado: string): string {
  const textos: Record<string, string> = {
    pendiente_pago: 'Pendiente de pago',
    en_revision: 'En revisión',
    observado: 'Observado',
    derivado: 'En trámite',
    en_atencion: 'En trámite',
    para_aprobacion: 'En trámite',
    resuelto: 'Resuelto',
    notificado: 'Notificado',
    archivado: 'Archivado',
  }
  return textos[estado] ?? estado.replaceAll('_', ' ')
}

/** Tamaño legible en megabytes con un decimal («1.0 MB»). */
export function megabytes(bytes: number): string {
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`
}
