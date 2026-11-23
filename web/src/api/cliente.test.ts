import { describe, expect, it, vi } from 'vitest'
import { crearClienteDeApi, resolver } from './cliente'
import { crearClienteDeConsultas, debeReintentar } from './consultas'
import { ErrorDeApi } from './errores'

const BASE = 'http://institucion.prueba/api'

function crearFetchSimulado(respuesta: () => Response) {
  return vi.fn<typeof fetch>(async () => respuesta())
}

function solicitudEnviada(simulado: ReturnType<typeof crearFetchSimulado>): Request {
  const primera = simulado.mock.calls[0]?.[0]
  expect(primera).toBeInstanceOf(Request)
  return primera as Request
}

describe('cliente de la API', () => {
  it('una consulta GET no agrega X-Requested-With y usa la ruta base', async () => {
    const simulado = crearFetchSimulado(() =>
      Response.json({ nombre: 'Colegio Los Andes', tipo: 'privada', subdominio: 'losandes', colorInstitucional: '#1F4E79' }),
    )
    const cliente = crearClienteDeApi({ baseUrl: BASE, fetch: simulado })

    const institucion = await resolver(cliente.GET('/institucion/actual'))

    expect(institucion.nombre).toBe('Colegio Los Andes')
    const solicitud = solicitudEnviada(simulado)
    expect(solicitud.url).toBe(`${BASE}/institucion/actual`)
    expect(solicitud.headers.get('X-Requested-With')).toBeNull()
  })

  it('una solicitud que modifica datos envía X-Requested-With: mpv', async () => {
    const simulado = crearFetchSimulado(() => new Response(null, { status: 204 }))
    const cliente = crearClienteDeApi({ baseUrl: BASE, fetch: simulado })

    await resolver(cliente.POST('/auth/cerrar-sesion'))

    const solicitud = solicitudEnviada(simulado)
    expect(solicitud.method).toBe('POST')
    expect(solicitud.headers.get('X-Requested-With')).toBe('mpv')
  })

  it('la solicitud envía la cookie de sesión solo al mismo origen', async () => {
    const simulado = crearFetchSimulado(() => new Response(null, { status: 204 }))
    const cliente = crearClienteDeApi({ baseUrl: BASE, fetch: simulado })

    await resolver(cliente.POST('/auth/cerrar-sesion'))

    expect(solicitudEnviada(simulado).credentials).toBe('same-origin')
  })

  it('un error problem+json se convierte en un ErrorDeApi con su código y su mensaje en español', async () => {
    const simulado = crearFetchSimulado(
      () =>
        new Response(
          JSON.stringify({ type: 'about:blank', title: 'No encontrada', status: 404, codigo: 'institucion_no_encontrada' }),
          { status: 404, headers: { 'Content-Type': 'application/problem+json' } },
        ),
    )
    const cliente = crearClienteDeApi({ baseUrl: BASE, fetch: simulado })

    const fallo = await resolver(cliente.GET('/institucion/actual')).catch((error: unknown) => error)

    expect(fallo).toBeInstanceOf(ErrorDeApi)
    const error = fallo as ErrorDeApi
    expect(error.estado).toBe(404)
    expect(error.codigo).toBe('institucion_no_encontrada')
    expect(error.message).toMatch(/institución/i)
  })

  it('un fallo de red se informa como sin_conexion', async () => {
    const simulado = vi.fn<typeof fetch>(async () => {
      throw new TypeError('Failed to fetch')
    })
    const cliente = crearClienteDeApi({ baseUrl: BASE, fetch: simulado })

    const fallo = await resolver(cliente.GET('/institucion/actual')).catch((error: unknown) => error)

    expect(fallo).toBeInstanceOf(ErrorDeApi)
    expect((fallo as ErrorDeApi).codigo).toBe('sin_conexion')
  })
})

describe('reintentos de TanStack Query', () => {
  it('no reintenta los errores 4xx de la API', () => {
    expect(debeReintentar(1, new ErrorDeApi(401, 'credenciales_invalidas'))).toBe(false)
    expect(debeReintentar(1, new ErrorDeApi(429, 'demasiadas_solicitudes'))).toBe(false)
  })

  it('reintenta una vez los 5xx y los fallos de red', () => {
    expect(debeReintentar(1, new ErrorDeApi(503, 'desconocido'))).toBe(true)
    expect(debeReintentar(2, new ErrorDeApi(503, 'desconocido'))).toBe(false)
    expect(debeReintentar(1, new ErrorDeApi(0, 'sin_conexion'))).toBe(true)
    expect(debeReintentar(1, new TypeError('red'))).toBe(true)
  })

  it('el cliente de consultas no reintenta las mutaciones', () => {
    const consultas = crearClienteDeConsultas()
    expect(consultas.getDefaultOptions().mutations?.retry).toBe(false)
    expect(consultas.getDefaultOptions().queries?.retry).toBe(debeReintentar)
  })
})
