/*
 * Ayudas comunes de las pruebas de pantallas (T073). La API se simula en la capa de red: el cliente es el mismo
 * `openapi-fetch` de la aplicación, de modo que las pruebas ejercitan las rutas, los métodos y los cuerpos tal como los
 * define el contrato y no direcciones escritas a mano en cada prueba.
 */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render } from '@testing-library/react'
import { StrictMode, type ReactElement } from 'react'
import { createMemoryRouter, RouterProvider, useLocation } from 'react-router'
import { vi } from 'vitest'
import { crearClienteDeApi } from '../api/cliente'

const BASE = 'http://api.prueba/api'

/** Respuestas simuladas por solicitud, con la clave `MÉTODO /ruta` (por ejemplo `POST /auth/iniciar-sesion`). */
export type RespuestasSimuladas = Record<string, () => Response | Promise<Response>>

interface Llamada {
  clave: string
  solicitud: Request
}

export interface ApiSimulada {
  cliente: ReturnType<typeof crearClienteDeApi>
  /** Cuántas veces se llamó a una solicitud. */
  veces: (clave: string) => number
  /** Cuerpo JSON de la llamada indicada (la primera por defecto). */
  cuerpoDe: (clave: string, indice?: number) => Promise<unknown>
  /** Copia de la solicitud indicada (para revisar un cuerpo multipart, por ejemplo). */
  solicitudDe: (clave: string, indice?: number) => Request
  /** Total de llamadas de red. */
  total: () => number
}

/** Columna `izquierda` o `derecha` de una pantalla en dos columnas (T382, RNF-30); falla si la pantalla no la tiene. */
export function columnaDe(lado: 'izquierda' | 'derecha'): HTMLElement {
  const columna = document.querySelector<HTMLElement>(`[data-columna="${lado}"]`)
  if (columna === null) {
    throw new Error(`La pantalla no tiene la columna ${lado}.`)
  }
  return columna
}

/** Respuesta de error de la API (`application/problem+json`) con su código estable. */
export function problema(estado: number, codigo: string, cabeceras: Record<string, string> = {}): Response {
  return new Response(JSON.stringify({ type: 'about:blank', title: codigo, status: estado, codigo }), {
    status: estado,
    headers: { 'Content-Type': 'application/problem+json', ...cabeceras },
  })
}

/** Crea un cliente de la API cuyas respuestas salen de la tabla indicada; una solicitud no prevista responde 500. */
export function simularApi(respuestas: RespuestasSimuladas): ApiSimulada {
  const llamadas: Llamada[] = []
  const red = vi.fn<typeof fetch>(async (entrada) => {
    const solicitud = (entrada as Request).clone()
    const ruta = new URL(solicitud.url).pathname.replace(/^\/api/, '')
    const clave = `${solicitud.method} ${ruta}`
    llamadas.push({ clave, solicitud })
    const respuesta = respuestas[clave]
    return respuesta === undefined ? problema(500, 'no_simulado') : respuesta()
  })

  return {
    cliente: crearClienteDeApi({ baseUrl: BASE, fetch: red }),
    veces: (clave) => llamadas.filter((l) => l.clave === clave).length,
    cuerpoDe: async (clave, indice = 0) => {
      const llamada = llamadas.filter((l) => l.clave === clave)[indice]
      if (llamada === undefined) {
        throw new Error(`No hubo una llamada ${indice + 1} a ${clave}.`)
      }
      return llamada.solicitud.clone().json()
    },
    solicitudDe: (clave, indice = 0) => {
      const llamada = llamadas.filter((l) => l.clave === clave)[indice]
      if (llamada === undefined) {
        throw new Error(`No hubo una llamada ${indice + 1} a ${clave}.`)
      }
      return llamada.solicitud.clone()
    },
    total: () => llamadas.length,
  }
}

function MostrarRuta() {
  const ubicacion = useLocation()
  return <p data-testid="ruta">{`${ubicacion.pathname}${ubicacion.search}`}</p>
}

/**
 * Muestra una pantalla dentro de un enrutador en memoria y de un proveedor de consultas sin reintentos. Un elemento
 * `data-testid="ruta"` informa la ruta actual para comprobar las redirecciones.
 */
export function renderizar(elemento: ReactElement, opciones: { ruta?: string; estricto?: boolean } = {}) {
  const consultas = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  const enrutador = createMemoryRouter(
    [
      {
        path: '*',
        element: (
          <>
            <MostrarRuta />
            {elemento}
          </>
        ),
      },
    ],
    { initialEntries: [opciones.ruta ?? '/'] },
  )
  const arbol = (
    <QueryClientProvider client={consultas}>
      <RouterProvider router={enrutador} />
    </QueryClientProvider>
  )
  return render(opciones.estricto === true ? <StrictMode>{arbol}</StrictMode> : arbol)
}
