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
  it('reenvía la ruta sin el prefijo /api, la consulta y el método al backend', async () => {
    const red = simularBackend()
    const { env } = entorno()

    await worker.fetch(new Request('https://losandes.mesadepartesvirtual.win/api/institucion/actual?x=1'), env)

    // El contrato publica la API bajo /api, pero los controladores no llevan ese prefijo: lo quita el Worker.
    const solicitud = enviada(red)
    expect(solicitud.url).toBe(`${ORIGEN}/institucion/actual?x=1`)
    expect(solicitud.method).toBe('GET')
  })

  it('el logotipo de desarrollo (/api/dev/logotipos/…) llega a la API y su política de contenido lo admite como imagen del propio origen (P060)', async () => {
    const red = simularBackend(() => new Response(new Uint8Array([0x89, 0x50]), { headers: { 'Content-Type': 'image/png' } }))
    const { env } = entorno()

    const respuesta = await worker.fetch(
      new Request('http://josequinones.mpv.localhost:5173/api/dev/logotipos/instituciones/x/logotipo/y.png'),
      env,
    )

    expect(enviada(red).url).toBe(`${ORIGEN}/dev/logotipos/instituciones/x/logotipo/y.png`)
    expect(respuesta.headers.get('Content-Type')).toBe('image/png')
    const imagenes = (respuesta.headers.get('Content-Security-Policy') ?? '').split(';').find((d) => d.trim().startsWith('img-src'))
    expect(imagenes).toContain("'self'")
  })

  it('/api sin más ruta llega a la raíz del backend', async () => {
    const red = simularBackend()
    const { env } = entorno()

    await worker.fetch(new Request('https://losandes.mesadepartesvirtual.win/api'), env)

    expect(enviada(red).url).toBe(`${ORIGEN}/`)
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
    // T454 (enmienda 24, R-227): la IP viaja en X-Visitor-IP; Cloudflare sobrescribe CF-Connecting-IP entre zonas.
    expect(solicitud.headers.get('X-Visitor-IP')).toBe('190.12.34.56')
    expect(solicitud.headers.has('CF-Connecting-IP')).toBe(false)
  })

  it('descarta los encabezados de confianza que envíe el visitante: no puede falsificarlos', async () => {
    const red = simularBackend()
    const { env } = entorno()

    await worker.fetch(
      new Request('https://losandes.mesadepartesvirtual.win/api/casilla', {
        headers: {
          'X-Forwarded-Host': 'otra.mesadepartesvirtual.win',
          'X-Origin-Secret': 'adivinado',
          'X-Visitor-IP': '1.2.3.4',
          'CF-Connecting-IP': '190.12.34.56',
        },
      }),
      env,
    )

    const solicitud = enviada(red)
    expect(solicitud.headers.get('X-Forwarded-Host')).toBe('losandes.mesadepartesvirtual.win')
    expect(solicitud.headers.get('X-Origin-Secret')).toBe('secreto-de-prueba')
    expect(solicitud.headers.get('X-Visitor-IP')).toBe('190.12.34.56')
  })

  it('no inventa una IP si la solicitud no trae CF-Connecting-IP, aunque el visitante envíe X-Visitor-IP', async () => {
    const red = simularBackend()
    const { env } = entorno()

    await worker.fetch(
      new Request('https://losandes.mesadepartesvirtual.win/api/casilla', { headers: { 'X-Visitor-IP': '1.2.3.4' } }),
      env,
    )

    expect(enviada(red).headers.has('X-Visitor-IP')).toBe(false)
    expect(enviada(red).headers.has('CF-Connecting-IP')).toBe(false)
  })

  it('el Host de la solicitud al backend es el de BACKEND_URL y no el del visitante: Render enruta por Host (T454)', async () => {
    const red = simularBackend()
    const { env } = entorno({ BACKEND_URL: 'https://mpv-api.onrender.com' })

    await worker.fetch(
      new Request('https://losandes.mesadepartesvirtual.win/api/casilla', { headers: { Host: 'losandes.mesadepartesvirtual.win' } }),
      env,
    )

    const solicitud = enviada(red)
    expect(new URL(solicitud.url).host).toBe('mpv-api.onrender.com')
    expect(solicitud.headers.has('Host')).toBe(false)
    expect(solicitud.headers.get('X-Forwarded-Host')).toBe('losandes.mesadepartesvirtual.win')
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

  it('sin activos (modo de desarrollo, T144) responde 404 a lo que no es /api, con los encabezados de seguridad', async () => {
    const { env } = entorno()
    const sinActivos: Env = { BACKEND_URL: env.BACKEND_URL, ORIGIN_SECRET: env.ORIGIN_SECRET }

    const respuesta = await worker.fetch(new Request('https://losandes.mpv.localhost:5173/ingresar'), sinActivos)

    expect(respuesta.status).toBe(404)
    expect(await respuesta.text()).toContain('no_encontrado')
    expect(respuesta.headers.get('Referrer-Policy')).toBe('no-referrer')
  })

  it('con un subdominio local y puerto reenvía el anfitrión completo (T144)', async () => {
    const red = simularBackend()
    const { env } = entorno()

    await worker.fetch(new Request('http://losandes.mpv.localhost:5173/api/institucion/actual'), env)

    expect(enviada(red).headers.get('X-Forwarded-Host')).toBe('losandes.mpv.localhost:5173')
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

  it('la política de contenido limita las imágenes al propio origen, a blob: (vista previa del logotipo) y a static.mesadepartesvirtual.win', async () => {
    for (const respuesta of await respuestas()) {
      const politica = respuesta.headers.get('Content-Security-Policy') ?? ''
      expect(politica).toContain("img-src 'self' blob: https://static.mesadepartesvirtual.win;")
      // P051: blob: solo en img-src; ninguna otra directiva lo admite ni tampoco data:.
      expect(politica.match(/blob:/g)).toHaveLength(1)
      expect(politica).not.toContain('data:')
      expect(politica).toContain("default-src 'self'")
      expect(politica).toContain("frame-ancestors 'none'")
      expect(politica).toContain("object-src 'none'")
      expect(politica).not.toContain('unsafe-eval')
      expect(politica).not.toMatch(/script-src[^;]*unsafe-inline/)
    }
  })
})
