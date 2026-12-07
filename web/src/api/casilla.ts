/*
 * Consultas de las notificaciones de la casilla (T409, enmienda 20, FR-294, PA-12). La pestaña Avisos lista las notificaciones del
 * titular con cuántas tiene sin leer; abrir una registra la primera lectura una sola vez y refresca la lista y los contadores.
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { clienteDeApi, resolver } from './cliente'
import type { components } from './esquema-modulo2'
import { sinNulos } from './sinNulos'

export type NotificacionDeCasilla = components['schemas']['Notificacion']

type ClienteDeLaApi = typeof clienteDeApi

export const CLAVE_DE_NOTIFICACIONES = ['casilla', 'notificaciones'] as const

/** Primera página de las notificaciones del titular, de la más reciente a la más antigua, con cuántas tiene sin leer. */
export function useNotificacionesDeLaCasilla(cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: CLAVE_DE_NOTIFICACIONES,
    queryFn: () => resolver(cliente.GET('/casilla/notificaciones', { params: { query: {} } })),
    retry: false,
  })
}

/**
 * La notificación abierta en su propia pantalla (pantalla 47, T447). El contrato no tiene otra consulta de una sola notificación, así
 * que se lee con `abrirNotificacion`, que registra la primera lectura una sola vez (PA-12): abrir la pantalla es el acuse de recibo.
 * Al leerla se refrescan la lista y los contadores de la casilla.
 */
export function useNotificacionAbierta(notificacionId: string, cliente: ClienteDeLaApi = clienteDeApi) {
  const consultas = useQueryClient()
  return useQuery({
    queryKey: [...CLAVE_DE_NOTIFICACIONES, notificacionId],
    queryFn: async () => {
      const notificacion = await resolver(
        cliente.POST('/casilla/notificaciones/{notificacionId}/abrir', { params: { path: { notificacionId } } }),
      )
      void consultas.invalidateQueries({ queryKey: CLAVE_DE_NOTIFICACIONES, exact: true })
      void consultas.invalidateQueries({ queryKey: ['casilla'], exact: true })
      return sinNulos(notificacion)
    },
    retry: false,
    staleTime: Infinity,
  })
}

/** Abre una notificación: registra la primera lectura (acuse automático) y refresca la lista y la casilla. */
export function useAbrirNotificacion(cliente: ClienteDeLaApi = clienteDeApi) {
  const consultas = useQueryClient()
  return useMutation({
    mutationFn: (notificacionId: string) =>
      resolver(cliente.POST('/casilla/notificaciones/{notificacionId}/abrir', { params: { path: { notificacionId } } })),
    onSuccess: () => {
      void consultas.invalidateQueries({ queryKey: CLAVE_DE_NOTIFICACIONES })
      void consultas.invalidateQueries({ queryKey: ['casilla'], exact: true })
    },
  })
}
