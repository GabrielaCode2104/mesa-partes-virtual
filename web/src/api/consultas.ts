/*
 * Configuración de TanStack Query (T069). Los errores de la API (4xx) no se reintentan: repetir una solicitud rechazada
 * por el servidor no cambia el resultado y, en un inicio de sesión, solo consumiría intentos. Los fallos de red y los 5xx
 * se reintentan una vez.
 */
import { QueryClient } from '@tanstack/react-query'
import { CODIGO_TIEMPO_AGOTADO, ErrorDeApi } from './errores'

const MAXIMO_DE_REINTENTOS = 1

/** Indica si una consulta fallida debe reintentarse. */
export function debeReintentar(cantidadDeFallos: number, error: unknown): boolean {
  if (error instanceof ErrorDeApi && error.estado >= 400 && error.estado < 500) {
    return false
  }
  // T522: una consulta que ya esperó el tiempo máximo no se repite sola; la persona decide con «Reintentar».
  if (error instanceof ErrorDeApi && error.codigo === CODIGO_TIEMPO_AGOTADO) {
    return false
  }
  return cantidadDeFallos <= MAXIMO_DE_REINTENTOS
}

/** Crea el cliente de consultas de la aplicación. */
export function crearClienteDeConsultas(): QueryClient {
  return new QueryClient({
    defaultOptions: {
      queries: {
        retry: debeReintentar,
        staleTime: 30_000,
        refetchOnWindowFocus: false,
      },
      mutations: { retry: false },
    },
  })
}
