/*
 * Consultas del pago con Mercado Pago (T274; FR-216 a FR-224). El navegador nunca envía el monto: `iniciarPago` no lleva cuerpo
 * y el servidor lo toma del expediente. El estado del pago solo se **lee** del servidor (FR-220): lo que Mercado Pago agrega a la
 * dirección de retorno no se reenvía ni se interpreta.
 */
import { useQuery } from '@tanstack/react-query'
import { clienteDeApi, resolver } from './cliente'
import type { components } from './esquema-modulo2'

export type PagoIniciado = components['schemas']['PagoIniciado']
export type EstadoDePago = components['schemas']['EstadoDePago']
export type PagoAprobado = components['schemas']['PagoAprobado']
export type MedioDePago = components['schemas']['MedioDePago']
export type EstadoDeCredenciales = components['schemas']['EstadoDeCredenciales']
export type CredencialesDePagoEntrada = components['schemas']['CredencialesDePagoEntrada']

type ClienteDeLaApi = typeof clienteDeApi

export const claveDelEstadoDelPago = (expedienteId: string) => ['pagos', 'estado', expedienteId] as const
export const CLAVE_DE_CREDENCIALES_DE_PAGO = ['admin', 'pagos', 'credenciales'] as const

/** Estado del pago guardado en el servidor; nunca cambia nada. */
export function useEstadoDelPago(expedienteId: string, cliente: ClienteDeLaApi = clienteDeApi, habilitado = true) {
  return useQuery({
    queryKey: claveDelEstadoDelPago(expedienteId),
    queryFn: () => resolver(cliente.GET('/expedientes/{expedienteId}/pagos/estado', { params: { path: { expedienteId } } })),
    enabled: habilitado,
  })
}

/** Inicia el pago sin cuerpo: el monto, la moneda y el trámite salen del expediente (FR-217). */
export function iniciarPago(expedienteId: string, cliente: ClienteDeLaApi = clienteDeApi): Promise<PagoIniciado> {
  return resolver(cliente.POST('/expedientes/{expedienteId}/pagos', { params: { path: { expedienteId } } }))
}

/**
 * «Actualizar estado» (T508, FR-321): el servidor consulta a Mercado Pago con la credencial de la institución y aplica el resultado
 * por el mismo procesamiento idempotente del webhook. No lleva cuerpo: el navegador no aporta ningún dato del pago. Responde 429 si se
 * pide más de una vez cada 5 segundos y 503 `pago_no_disponible` si Mercado Pago no responde.
 */
export function reconsultarPago(expedienteId: string, cliente: ClienteDeLaApi = clienteDeApi): Promise<EstadoDePago> {
  return resolver(cliente.POST('/expedientes/{expedienteId}/pagos/reconsultar', { params: { path: { expedienteId } } }))
}

/** Estado de las credenciales de la institución: nunca trae el token ni el secreto, solo el final del token. */
export function useCredencialesDePago(cliente: ClienteDeLaApi = clienteDeApi) {
  return useQuery({
    queryKey: CLAVE_DE_CREDENCIALES_DE_PAGO,
    queryFn: () => resolver(cliente.GET('/admin/pagos/credenciales')),
  })
}

export function guardarCredencialesDePago(entrada: CredencialesDePagoEntrada, cliente: ClienteDeLaApi = clienteDeApi): Promise<EstadoDeCredenciales> {
  return resolver(cliente.PUT('/admin/pagos/credenciales', { body: entrada }))
}
