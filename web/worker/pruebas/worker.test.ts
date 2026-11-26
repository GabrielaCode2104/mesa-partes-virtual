import { afterEach, describe, expect, it, vi } from 'vitest'
import worker, { type Env } from '../src/index'

const ORIGEN = 'https://backend.prueba'

function entorno(cambios: Partial<Env> = {}) {
  const activos = vi.fn(async (_: Request) => new Response('<!doctype html><title>app</title>', { headers: { 'Content-Type': 'text/html' } }))
  const env = { ASSETS: { fetch: activos } as unknown as Fetcher, BACKEND_URL: ORIGEN, ORIGIN_SECRET: 'secreto-de-prueba', ...cambios } satisfies Env
  return { env, activos }
}

function simularBackend(respuesta: () => Response | Promise<Response> = () => Response.json({ ok: true })) {
  const red = vi.fn(async (_: Request, __?: RequestInit) => respuesta())
  vi.stubGlobal('fetch', red)
  return red
}

/** La solicitud que el Worker envió al backend. */
function enviada(red: ReturnType<typeof simularBackend>): Request {
  return red.mock.calls[0]?.[0] as Request
}

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('enrutamiento de /api hacia el backend', () => {
  it('reenvía la ruta, la consulta y el método al backend', async () => {
    const red = simularBackend()
    const { env } = entorno()

    await worker.fetch(new Request('https://losandes.mesadepartesvirtual.win/api/institucion/actual?x=1'), env)

    const solicitud = enviada(red)
    expect(solicitud.url).toBe(`${ORIGEN}/api/institucion/actual?x=1`)
    expect(solicitud.method).toBe('GET')
  })

  it('reenvía el cuerpo de una solicitud que modifica datos', async () => {
    const red = simularBackend()
    const { env } = entorno()

    await worker.fetch(
      new Request('https://losandes.mesadepartesvirtual.win/api/auth/iniciar-sesion', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'mpv' },
        body: JSON.stringify({ dni: '45879123' }),
      }),
      env,
    )

    const solicitud = enviada(red)
    expect(solicitud.method).toBe('POST')
    expect(solicitud.headers.get('X-Requested-With')).toBe('mpv')
    expect(await solicitud.json()).toEqual({ dni: '45879123' })
  })

  it('inyecta el anfitrión original, el secreto de origen y la IP del visitante', async () => {
    const red = simularBackend()
    const { env } = entorno()

    await worker.fetch(
      new Request('https://losandes.mesadepartesvirtual.win/api/casilla', { headers: { 'CF-Connecting-IP': '190.12.34.56' } }),
      env,
    )

    const solicitud = enviada(red)
    expect(solicitud.headers.get('X-Forwarded-Host')).toBe('losandes.mesadepartesvirtual.win')
    expect(solicitud.headers.get('X-Origin-Secret')).toBe('secreto-de-prueba')
    expect(solicitud.headers.get('CF-Connecting-IP')).toBe('190.12.34.56')
  })

  it('descarta los encabezados de confianza que envíe el visitante: no puede falsificarlos', async () => {
    const red = simularBackend()
    const { env } = entorno()

    await worker.fetch(
      new Request('https://losandes.mesadepartesvirtual.win/api/casilla', {
        headers: { 'X-Forwarded-Host': 'otra.mesadepartesvirtual.win', 'X-Origin-Secret': 'adivinado' },
      }),
      env,
    )

    const solicitud = enviada(red)
    expect(solicitud.headers.get('X-Forwarded-Host')).toBe('losandes.mesadepartesvirtual.win')
    expect(solicitud.headers.get('X-Origin-Secret')).toBe('secreto-de-prueba')
  })

  it('no inventa una IP si la solicitud no trae CF-Connecting-IP', async () => {
    const red = simularBackend()
    const { env } = entorno()

    await worker.fetch(new Request('https://losandes.mesadepartesvirtual.win/api/casilla'), env)

    expect(enviada(red).headers.has('CF-Connecting-IP')).toBe(false)
  })

  it('no sigue redirecciones: la respuesta del backend pasa tal cual (FR-042 diferido)', async () => {
    const red = simularBackend(() => new Response(null, { status: 308, headers: { Location: 'https://otra.prueba/' } }))
    const { env } = entorno()

    const respuesta = await worker.fetch(new Request('https://losandes.mesadepartesvirtual.win/api/casilla'), env)

    expect(red.mock.calls[0]?.[1]).toMatchObject({ redirect: 'manual' })
    expect(respuesta.status).toBe(308)
  })

  it('conserva la cookie de sesión y el estado que responde el backend', async () => {
    simularBackend(() => new Response('{}', { status: 201, headers: { 'Set-Cookie': '__Host-mpv_sesion=abc; Secure; HttpOnly; Path=/' } }))
    const { env } = entorno()

    const respuesta = await worker.fetch(new Request('https://losandes.mesadepartesvirtual.win/api/auth/sesion'), env)

    expect(respuesta.status).toBe(201)
    expect(respuesta.headers.get('Set-Cookie')).toContain('__Host-mpv_sesion=abc')
  })

  it('solo enruta /api y /api/...: /apiario es de la aplicación', async () => {
    const red = simularBackend()
    const { env, activos } = entorno()

    await worker.fetch(new Request('https://losandes.mesadepartesvirtual.win/apiario'), env)

    expect(red).not.toHaveBeenCalled()
    expect(activos).toHaveBeenCalledOnce()
  })

  it('si el backend no responde, devuelve 502 sin revelar la dirección ni el secreto', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => Promise.reject(new TypeError('fallo de red'))))
    const { env } = entorno()

    const respuesta = await worker.fetch(new Request('https://losandes.mesadepartesvirtual.win/api/casilla'), env)

    expect(respuesta.status).toBe(502)
    const texto = await respuesta.text()
    expect(texto).toContain('origen_no_disponible')
    expect(texto).not.toContain('backend.prueba')
    expect(texto).not.toContain('secreto-de-prueba')
  })

  it.each([{ BACKEND_URL: '' }, { ORIGIN_SECRET: '' }])('sin configuración (%j) responde 503 y no llama al backend', async (cambios) => {
    const red = simularBackend()
    const { env } = entorno(cambios)

    const respuesta = await worker.fetch(new Request('https://losandes.mesadepartesvirtual.win/api/casilla'), env)

    expect(respuesta.status).toBe(503)
    expect(red).not.toHaveBeenCalled()
  })
})

describe('aplicación y activos', () => {
  it('sirve la aplicación desde los activos', async () => {
    const { env, activos } = entorno()

    const respuesta = await worker.fetch(new Request('https://losandes.mesadepartesvirtual.win/ingresar'), env)

    expect(activos).toHaveBeenCalledOnce()
    expect(await respuesta.text()).toContain('<title>app</title>')
  })

  it('solo admite GET y HEAD en la aplicación', async () => {
    const { env, activos } = entorno()

    const respuesta = await worker.fetch(new Request('https://losandes.mesadepartesvirtual.win/ingresar', { method: 'POST' }), env)

    expect(respuesta.status).toBe(405)
    expect(respuesta.headers.get('Allow')).toBe('GET, HEAD')
    expect(activos).not.toHaveBeenCalled()
  })
})

describe('encabezados de seguridad', () => {
  async function respuestas() {
    simularBackend()
    const { env } = entorno()
    return [
      await worker.fetch(new Request('https://losandes.mesadepartesvirtual.win/'), env),
      await worker.fetch(new Request('https://losandes.mesadepartesvirtual.win/api/casilla'), env),
      await worker.fetch(new Request('https://losandes.mesadepartesvirtual.win/ingresar', { method: 'POST' }), env),
    ]
  }

  it('toda respuesta lleva Referrer-Policy: no-referrer y nosniff', async () => {
    for (const respuesta of await respuestas()) {
      expect(respuesta.headers.get('Referrer-Policy')).toBe('no-referrer')
      expect(respuesta.headers.get('X-Content-Type-Options')).toBe('nosniff')
    }
  })

  it('la política de contenido limita las imágenes al propio origen y a static.mesadepartesvirtual.win', async () => {
    for (const respuesta of await respuestas()) {
      const politica = respuesta.headers.get('Content-Security-Policy') ?? ''
      expect(politica).toContain("img-src 'self' https://static.mesadepartesvirtual.win;")
      expect(politica).toContain("default-src 'self'")
      expect(politica).toContain("frame-ancestors 'none'")
      expect(politica).toContain("object-src 'none'")
      expect(politica).not.toContain('unsafe-eval')
      expect(politica).not.toMatch(/script-src[^;]*unsafe-inline/)
    }
  })
})
