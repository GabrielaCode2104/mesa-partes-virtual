/*
 * Consultas de las notificaciones de la casilla (T409, enmienda 20, FR-294, PA-12). La pestaña Avisos lista las notificaciones del
 * titular con cuántas tiene sin leer; abrir una registra la primera lectura una sola vez y refresca la lista y los contadores.
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { clienteDeApi, resolver } from './cliente'
import type { components } from './esquema-modulo2'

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
