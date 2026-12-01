/*
 * Cliente de la API (T069, RNF-12). Los tipos salen de `esquema.d.ts`, generado desde
 * specs/001-instituciones-auth-casilla/contracts/openapi.yaml con `npm run api:generar`: si el contrato cambia, el
 * compilador señala lo que hay que ajustar.
 *
 * La API se sirve en el mismo origen de cada institución bajo /api (research.md R-01); la institución la determina el
 * servidor por el subdominio, así que ninguna solicitud lleva el identificador de institución. La sesión viaja en la
 * cookie __Host-mpv_sesion (HttpOnly), que el navegador envía solo.
 */
import createClient, { type Middleware } from 'openapi-fetch'
import { aErrorDeApi, errorSinConexion } from './errores'
import type { paths } from './esquema'
import type { paths as rutasDelModulo2 } from './esquema-modulo2'

/**
 * Rutas de la API de los dos módulos (T231). `/admin/horario` está en ambos contratos: el del módulo 2 solo agrega el 409
 * `horario_con_tramites_activos` (FR-264), así que se usa la definición del módulo 1 y el 409 se lee del error.
 */
export type RutasDeLaApi = paths & Omit<rutasDelModulo2, keyof paths>

/** Ruta base de la API en el mismo origen que la interfaz. */
export const RUTA_BASE_DE_LA_API = '/api'

const METODOS_SIN_CAMBIOS = new Set(['GET', 'HEAD', 'OPTIONS'])

/**
 * Protección CSRF (FR-045): toda solicitud que modifica datos envía `X-Requested-With: mpv`, que un formulario de otro
 * sitio no puede agregar.
 */
export const proteccionCsrf: Middleware = {
  onRequest({ request }) {
    if (!METODOS_SIN_CAMBIOS.has(request.method.toUpperCase())) {
      request.headers.set('X-Requested-With', 'mpv')
    }
    return request
  },
}

export interface OpcionesDelCliente {
  baseUrl?: string
  /** Función de red; las pruebas pasan una simulada. */
  fetch?: typeof globalThis.fetch
}

/** Crea el cliente tipado de la API. */
export function crearClienteDeApi(opciones: OpcionesDelCliente = {}) {
  const cliente = createClient<RutasDeLaApi>({
    baseUrl: opciones.baseUrl ?? RUTA_BASE_DE_LA_API,
    credentials: 'same-origin',
    ...(opciones.fetch === undefined ? {} : { fetch: opciones.fetch }),
  })
  cliente.use(proteccionCsrf)
  return cliente
}

/** Cliente compartido de la aplicación. */
export const clienteDeApi = crearClienteDeApi()

interface Resultado<T> {
  data?: T
  error?: unknown
  response: Response
}

/**
 * Convierte el resultado de una llamada del cliente en su dato, o lanza un `ErrorDeApi` con el código estable y el
 * mensaje en español. Así las consultas y mutaciones de TanStack Query reciben siempre un `ErrorDeApi`. Un fallo de red
 * se informa como `sin_conexion`.
 */
export async function resolver<T>(llamada: Promise<Resultado<T>>): Promise<T> {
  let resultado: Resultado<T>
  try {
    resultado = await llamada
  } catch {
    throw errorSinConexion()
  }

  if (resultado.error !== undefined || !resultado.response.ok) {
    throw aErrorDeApi(resultado.response, resultado.error)
  }
  return resultado.data as T
}
