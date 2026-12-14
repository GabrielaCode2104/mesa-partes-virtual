/*
 * Consultas y acciones del personal sobre los expedientes (T291, T292, FR-229 a FR-240, FR-256). Los tipos salen de
 * `esquema-modulo2.d.ts`. Cada acción envía la versión que vio la persona (`versionEsperada`, FR-238).
 */
import { useInfiniteQuery, useMutation, useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query'
import { clienteDeApi, resolver, RUTA_BASE_DE_LA_API } from './cliente'
import { aErrorDeApi, errorSinConexion } from './errores'
import type { components } from './esquema-modulo2'
import { sinNulos } from './sinNulos'

export type ElementoDeBandeja = components['schemas']['BandejaElemento']
export type PaginaDeBandeja = components['schemas']['BandejaPagina']
export type ExpedienteDeGestion = components['schemas']['ExpedienteDeGestion']
export type AdjuntoDeGestion = components['schemas']['Adjunto']
export type VistaDeBandeja =
  | 'en_revision'
  | 'observados'
  | 'derivados'
  | 'en_atencion'
  | 'para_aprobacion'
  | 'por_notificar'
  | 'notificados'
  | 'seguimiento'

type ClienteDeLaApi = typeof clienteDeApi

export const CLAVE_DE_GESTION = ['gestion'] as const
const CLAVE_DE_LAS_BANDEJAS = [...CLAVE_DE_GESTION, 'bandeja'] as const
const CLAVE_DE_LAS_ALERTAS = [...CLAVE_DE_GESTION, 'alertas'] as const

/** Clave del expediente del personal en la caché de consultas. */
export const claveDelExpedienteDeGestion = (expedienteId: string) => [...CLAVE_DE_GESTION, 'expediente', expedienteId] as const

/** Después de una acción cambian las bandejas y las alertas, no el expediente, que ya trae la respuesta de la acción. */
function invalidarLasListas(consultas: QueryClient) {
  return Promise.all([
    consultas.invalidateQueries({ queryKey: CLAVE_DE_LAS_BANDEJAS }),
    consultas.invalidateQueries({ queryKey: CLAVE_DE_LAS_ALERTAS }),
  ])
}

/** Una bandeja del rol, de a una página; cada página nueva se agrega a las anteriores (`Ver más expedientes`). */
export function useBandeja(vista: VistaDeBandeja, cliente: ClienteDeLaApi = clienteDeApi) {
  return useInfiniteQuery({
    queryKey: [...CLAVE_DE_LAS_BANDEJAS, vista],
    initialPageParam: 1,
    queryFn: async ({ pageParam }) => sinNulos(await resolver(cliente.GET('/gestion/bandeja', { params: { query: { vista, pagina: pageParam } } }))),
    getNextPageParam: (ultima, paginas) => {
      const cargados = paginas.reduce((suma, pagina) => suma + pagina.elementos.length, 0)
      return ultima.elementos.length > 0 && cargados < ultima.total ? ultima.pagina + 1 : undefined
    },
    retry: false,
  })
}

/** Cuántos expedientes de la institución están por vencer o vencidos (FR-256). */
export function useAlertasDeGestion(cliente: ClienteDeLaApi = clienteDeApi, habilitado = true) {
  return useQuery({
    queryKey: CLAVE_DE_LAS_ALERTAS,
    queryFn: () => resolver(cliente.GET('/gestion/alertas')),
    enabled: habilitado,
    retry: false,
  })
}

/** El expediente con su hoja de ruta y las acciones que su rol puede hacer; uno propio responde 403 `expediente_propio`. */
export function useExpedienteDeGestion(expedienteId: string, cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: claveDelExpedienteDeGestion(expedienteId),
    queryFn: async () => sinNulos(await resolver(cliente.GET('/gestion/expedientes/{expedienteId}', { params: { path: { expedienteId } } }))),
    retry: false,
  })
}

/** Áreas activas de la institución para elegir el destino de una derivación, ya ordenadas por nombre. */
export function useAreasDeGestion(cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: [...CLAVE_DE_GESTION, 'areas'],
    queryFn: async () => (await resolver(cliente.GET('/gestion/areas'))).areas,
    retry: false,
  })
}

/** Archiva como no presentado un expediente observado con la subsanación vencida (FR-231). */
export function useArchivarExpediente(cliente: ClienteDeLaApi = clienteDeApi) {
  const consultas = useQueryClient()
  return useMutation({
    mutationFn: (entrada: { expedienteId: string; versionEsperada: number; motivo: string }) =>
      resolver(
        cliente.POST('/gestion/expedientes/{expedienteId}/archivar', {
          params: { path: { expedienteId: entrada.expedienteId } },
          body: { versionEsperada: entrada.versionEsperada, motivo: entrada.motivo },
        }),
      ),
    onSuccess: () => invalidarLasListas(consultas),
  })
}

/** La persona toma el expediente derivado a su área y queda en atención (FR-239). */
export function useTomarExpediente(cliente: ClienteDeLaApi = clienteDeApi) {
  const consultas = useQueryClient()
  return useMutation({
    mutationFn: (entrada: { expedienteId: string; versionEsperada: number }) =>
      resolver(
        cliente.POST('/gestion/expedientes/{expedienteId}/tomar', {
          params: { path: { expedienteId: entrada.expedienteId } },
          body: { versionEsperada: entrada.versionEsperada },
        }),
      ),
    onSuccess: () => invalidarLasListas(consultas),
  })
}

/** Devuelve el expediente al área anterior con su motivo (FR-234). */
export function useDevolverExpediente(cliente: ClienteDeLaApi = clienteDeApi) {
  const consultas = useQueryClient()
  return useMutation({
    mutationFn: (entrada: { expedienteId: string; versionEsperada: number; motivo: string; tipo?: 'correccion' | 'complemento' }) =>
      resolver(
        cliente.POST('/gestion/expedientes/{expedienteId}/devolver', {
          params: { path: { expedienteId: entrada.expedienteId } },
          body: { versionEsperada: entrada.versionEsperada, motivo: entrada.motivo, tipo: entrada.tipo ?? 'correccion' },
        }),
      ),
    onSuccess: () => invalidarLasListas(consultas),
  })
}

/**
 * Da el visto bueno de la oficina y deriva al siguiente paso en una sola operación (T499, FR-313). Sin `areaDestinoId` deriva al
 * siguiente paso de la ruta; con otro destino es un desvío y la API exige el `motivo`.
 */
export function useDarVistoBuenoYDerivar(cliente: ClienteDeLaApi = clienteDeApi) {
  const consultas = useQueryClient()
  return useMutation({
    mutationFn: (entrada: { expedienteId: string; versionEsperada: number; areaDestinoId?: string; motivo?: string }) =>
      resolver(
        cliente.POST('/gestion/expedientes/{expedienteId}/dar-visto-bueno-y-derivar', {
          params: { path: { expedienteId: entrada.expedienteId } },
          body: {
            versionEsperada: entrada.versionEsperada,
            ...(entrada.areaDestinoId === undefined ? {} : { areaDestinoId: entrada.areaDestinoId }),
            ...(entrada.motivo === undefined ? {} : { motivo: entrada.motivo }),
          },
        }),
      ),
    onSuccess: () => invalidarLasListas(consultas),
  })
}

/** Envía el expediente en atención, con su respuesta ya guardada, a aprobación y firma (FR-239). */
export function useEnviarAAprobacion(cliente: ClienteDeLaApi = clienteDeApi) {
  const consultas = useQueryClient()
  return useMutation({
    mutationFn: (entrada: { expedienteId: string; versionEsperada: number }) =>
      resolver(
        cliente.POST('/gestion/expedientes/{expedienteId}/enviar-a-aprobacion', {
          params: { path: { expedienteId: entrada.expedienteId } },
          body: { versionEsperada: entrada.versionEsperada },
        }),
      ),
    onSuccess: () => invalidarLasListas(consultas),
  })
}

/**
 * Aprueba o deniega y firma con firma electrónica simple (T305, FR-246, FR-247). El motivo solo viaja al denegar: con aprobar la API
 * lo rechaza, así que no se envía.
 */
export function useResolverExpediente(cliente: ClienteDeLaApi = clienteDeApi) {
  const consultas = useQueryClient()
  return useMutation({
    mutationFn: (entrada: { expedienteId: string; versionEsperada: number; resultado: 'aprobado' | 'denegado'; motivo?: string }) =>
      resolver(
        cliente.POST('/gestion/expedientes/{expedienteId}/resolver', {
          params: { path: { expedienteId: entrada.expedienteId } },
          body:
            entrada.resultado === 'denegado'
              ? { versionEsperada: entrada.versionEsperada, resultado: 'denegado', motivo: entrada.motivo ?? '' }
              : { versionEsperada: entrada.versionEsperada, resultado: 'aprobado' },
        }),
      ),
    onSuccess: () => invalidarLasListas(consultas),
  })
}

/**
 * Notifica la respuesta firmada en la casilla del solicitante (T447, enmienda 23, FR-248 a FR-250, FR-303, FR-304): deposita, emite la
 * constancia y deja en la bandeja de salida el aviso por correo y, con el canal SMS encendido y un celular verificado, el del SMS.
 */
export function useNotificarExpediente(cliente: ClienteDeLaApi = clienteDeApi) {
  const consultas = useQueryClient()
  return useMutation({
    mutationFn: (entrada: { expedienteId: string; versionEsperada: number }) =>
      resolver(
        cliente.POST('/gestion/expedientes/{expedienteId}/notificar', {
          params: { path: { expedienteId: entrada.expedienteId } },
          body: { versionEsperada: entrada.versionEsperada },
        }),
      ),
    onSuccess: () => invalidarLasListas(consultas),
  })
}

export type Verificacion = { clave: string; conforme: boolean }

/** Verifica los requisitos y deriva el expediente al área elegida, con el motivo si se aparta de la ruta sugerida (FR-229, FR-236). */
export function useVerificarYDerivar(cliente: ClienteDeLaApi = clienteDeApi) {
  const consultas = useQueryClient()
  return useMutation({
    mutationFn: (entrada: {
      expedienteId: string
      versionEsperada: number
      verificaciones: Verificacion[]
      areaId: string
      indicacion?: string
      motivoDesvio?: string
    }) =>
      resolver(
        cliente.POST('/gestion/expedientes/{expedienteId}/verificar-y-derivar', {
          params: { path: { expedienteId: entrada.expedienteId } },
          body: {
            versionEsperada: entrada.versionEsperada,
            verificaciones: entrada.verificaciones,
            destino: { areaId: entrada.areaId },
            ...(entrada.indicacion === undefined ? {} : { indicacion: entrada.indicacion }),
            ...(entrada.motivoDesvio === undefined ? {} : { motivoDesvio: entrada.motivoDesvio }),
          },
        }),
      ),
    onSuccess: () => invalidarLasListas(consultas),
  })
}

/** Observa el expediente con su motivo y los requisitos observados; el plazo de atención queda suspendido (FR-231). */
export function useObservarExpediente(cliente: ClienteDeLaApi = clienteDeApi) {
  const consultas = useQueryClient()
  return useMutation({
    mutationFn: (entrada: { expedienteId: string; versionEsperada: number; motivo: string; requisitosObservados: string[] }) =>
      resolver(
        cliente.POST('/gestion/expedientes/{expedienteId}/observar', {
          params: { path: { expedienteId: entrada.expedienteId } },
          body: {
            versionEsperada: entrada.versionEsperada,
            motivo: entrada.motivo,
            requisitosObservados: entrada.requisitosObservados,
          },
        }),
      ),
    onSuccess: () => invalidarLasListas(consultas),
  })
}

/** Sube la respuesta en PDF del expediente en atención; falla con un `ErrorDeApi` (FR-239). */
export type SubirRespuesta = (expedienteId: string, archivo: File, versionEsperada: number) => Promise<AdjuntoDeGestion>

/** Subida real de la respuesta con `fetch` al mismo origen, con la cookie de sesión y la protección CSRF. */
export const subirRespuestaDelExpediente: SubirRespuesta = (expedienteId, archivo, versionEsperada) =>
  subirAlExpediente('respuesta', expedienteId, archivo, versionEsperada)

/** Sube un documento interno del expediente (T498, FR-311); las pruebas pasan una simulada. */
export type SubirDocumentoInterno = SubirRespuesta

/** Subida real de un documento interno, con las mismas cabeceras y errores que la respuesta. */
export const subirDocumentoInternoDelExpediente: SubirDocumentoInterno = (expedienteId, archivo, versionEsperada) =>
  subirAlExpediente('documentos-internos', expedienteId, archivo, versionEsperada)

async function subirAlExpediente(ruta: string, expedienteId: string, archivo: File, versionEsperada: number): Promise<AdjuntoDeGestion> {
  const formulario = new FormData()
  formulario.append('archivo', archivo)
  formulario.append('versionEsperada', String(versionEsperada))
  let respuesta: Response
  try {
    respuesta = await fetch(`${RUTA_BASE_DE_LA_API}/gestion/expedientes/${encodeURIComponent(expedienteId)}/${ruta}`, {
      method: 'POST',
      headers: { 'X-Requested-With': 'mpv' },
      credentials: 'same-origin',
      body: formulario,
    })
  } catch {
    throw errorSinConexion()
  }
  const texto = await respuesta.text()
  let cuerpo: unknown
  try {
    cuerpo = texto === '' ? undefined : JSON.parse(texto)
  } catch {
    cuerpo = undefined
  }
  if (!respuesta.ok) {
    throw aErrorDeApi(respuesta, cuerpo)
  }
  return cuerpo as AdjuntoDeGestion
}
