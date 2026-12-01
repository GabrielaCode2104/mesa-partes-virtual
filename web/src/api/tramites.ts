/*
 * Consultas del catálogo de trámites (T231, módulo 2: FR-201 a FR-206, FR-205). Los tipos salen de `esquema-modulo2.d.ts`
 * (generado con `npm run api:generar`). Cada hook recibe el cliente para que las pruebas pasen uno simulado; la institución la
 * determina el servidor por el subdominio, nunca se envía.
 */
import { useQuery } from '@tanstack/react-query'
import { clienteDeApi, resolver } from './cliente'
import type { components } from './esquema-modulo2'

export type TramitePublico = components['schemas']['TramitePublico']
export type RequisitoPublico = components['schemas']['RequisitoPublico']
export type TramiteAdmin = components['schemas']['TramiteAdmin']
export type TramiteEntrada = components['schemas']['TramiteEntrada']
export type TramiteGuardado = components['schemas']['TramiteGuardado']
export type ConfiguracionDeTramites = components['schemas']['ConfiguracionDeTramites']

export const CLAVE_DE_LOS_TRAMITES_PUBLICOS = ['tramites'] as const
export const CLAVE_DE_LOS_TRAMITES_DE_ADMINISTRACION = ['admin', 'tramites'] as const
export const CLAVE_DE_LA_CONFIGURACION_DE_TRAMITES = ['admin', 'configuracion-tramites'] as const
export const CLAVE_DEL_HORARIO = ['admin', 'horario'] as const

export type ClienteDeLaApi = typeof clienteDeApi

/** Catálogo público: solo los trámites activos de la institución (sin sesión). */
export function useTramitesPublicos(cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: CLAVE_DE_LOS_TRAMITES_PUBLICOS,
    queryFn: async () => (await resolver(cliente.GET('/tramites'))).tramites,
  })
}

/** Detalle público de un trámite; uno inactivo o ajeno responde 404. */
export function useTramitePublico(tramiteId: string, cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: [...CLAVE_DE_LOS_TRAMITES_PUBLICOS, tramiteId],
    queryFn: () => resolver(cliente.GET('/tramites/{tramiteId}', { params: { path: { tramiteId } } })),
  })
}

/** Trámites de la institución para su administrador: activos e inactivos, con la ruta. */
export function useTramitesAdmin(cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: CLAVE_DE_LOS_TRAMITES_DE_ADMINISTRACION,
    queryFn: async () => (await resolver(cliente.GET('/admin/tramites'))).tramites,
  })
}

/** Un trámite de la administración; sin identificador la consulta queda desactivada (formulario de creación). */
export function useTramiteAdmin(tramiteId: string | undefined, cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: [...CLAVE_DE_LOS_TRAMITES_DE_ADMINISTRACION, tramiteId],
    enabled: tramiteId !== undefined,
    queryFn: () => resolver(cliente.GET('/admin/tramites/{tramiteId}', { params: { path: { tramiteId: tramiteId! } } })),
  })
}

/** Plazo de subsanación y umbral de «por vencer» de la institución (valen 2 y 0 si no los configuró). */
export function useConfiguracionDeTramites(cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: CLAVE_DE_LA_CONFIGURACION_DE_TRAMITES,
    queryFn: () => resolver(cliente.GET('/admin/configuracion-tramites')),
  })
}

/** Horario de atención de la institución: sin tramos, no se puede activar ningún trámite (FR-260). */
export function useHorarioDeLaInstitucion(cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({ queryKey: CLAVE_DEL_HORARIO, queryFn: () => resolver(cliente.GET('/admin/horario')) })
}
