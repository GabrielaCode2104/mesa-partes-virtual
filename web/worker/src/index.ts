/*
 * Worker de Cloudflare (T084, research.md R-01). Atiende todos los subdominios de la plataforma:
 *  - sirve la aplicación y sus activos;
 *  - enruta /api/* al backend, inyectando el anfitrión original (X-Forwarded-Host), el secreto de origen
 *    (X-Origin-Secret, nombre fijado en T032) y la IP del visitante (CF-Connecting-IP);
 *  - agrega Referrer-Policy y la política de seguridad de contenido a toda respuesta.
 *
 * No redirige: la corrección de subdominio con redirección está diferida (FR-042). La institución la determina el
 * backend por el anfitrión; el Worker no la conoce ni la valida.
 */

export interface Env {
  /** Activos de la aplicación (`[assets]` de wrangler.toml). */
  ASSETS: Fetcher
  /** Dirección del backend; se completa al desplegarlo (T138). */
  BACKEND_URL: string
  /** Secreto compartido con el backend (`Worker:SecretoOrigen`); se registra con `wrangler secret put`. */
  ORIGIN_SECRET: string
}

/** Nombre fijado por el backend en `ResolucionDeInstitucionMiddleware.EncabezadoDelSecreto`. */
const ENCABEZADO_DEL_SECRETO = 'X-Origin-Secret'
const ENCABEZADO_DEL_ANFITRION = 'X-Forwarded-Host'
const ENCABEZADO_DE_LA_IP = 'CF-Connecting-IP'

/** Imágenes solo del propio origen y de los logotipos (R-01, condición 5); sin scripts ni estilos en línea. */
const POLITICA_DE_CONTENIDO = [
  "default-src 'self'",
  "script-src 'self'",
  "style-src 'self'",
  "img-src 'self' https://static.mesadepartesvirtual.win",
  "font-src 'self'",
  "connect-src 'self'",
  "object-src 'none'",
  "base-uri 'self'",
  "form-action 'self'",
  "frame-ancestors 'none'",
].join('; ') + ';'

function esRutaDeLaApi(ruta: string): boolean {
  return ruta === '/api' || ruta.startsWith('/api/')
}

/** Copia la respuesta con los encabezados de seguridad; la original puede ser inmutable (activos). */
function conSeguridad(respuesta: Response): Response {
  const protegida = new Response(respuesta.body, respuesta)
  protegida.headers.set('Referrer-Policy', 'no-referrer')
  protegida.headers.set('Content-Security-Policy', POLITICA_DE_CONTENIDO)
  protegida.headers.set('X-Content-Type-Options', 'nosniff')
  return protegida
}

/** Error en el formato de la API (`application/problem+json` con `codigo` estable), sin datos internos. */
function problema(estado: number, codigo: string, titulo: string): Response {
  return new Response(JSON.stringify({ type: 'about:blank', title: titulo, status: estado, codigo }), {
    status: estado,
    headers: { 'Content-Type': 'application/problem+json' },
  })
}

async function reenviarALaApi(solicitud: Request, url: URL, env: Env): Promise<Response> {
  if (!env.BACKEND_URL || !env.ORIGIN_SECRET) {
    return problema(503, 'worker_no_configurado', 'El servicio no está configurado.')
  }

  const destino = new URL(url.pathname + url.search, env.BACKEND_URL)
  const saliente = new Request(destino, solicitud)
  // Los encabezados de confianza los fija el Worker: lo que envíe el visitante se descarta.
  saliente.headers.delete(ENCABEZADO_DEL_ANFITRION)
  saliente.headers.delete(ENCABEZADO_DEL_SECRETO)
  saliente.headers.set(ENCABEZADO_DEL_ANFITRION, url.host)
  saliente.headers.set(ENCABEZADO_DEL_SECRETO, env.ORIGIN_SECRET)
  const ip = solicitud.headers.get(ENCABEZADO_DE_LA_IP)
  if (ip !== null) {
    saliente.headers.set(ENCABEZADO_DE_LA_IP, ip)
  }

  try {
    return await fetch(saliente, { redirect: 'manual' })
  } catch {
    return problema(502, 'origen_no_disponible', 'No pudimos comunicarnos con el servicio.')
  }
}

export default {
  async fetch(solicitud: Request, env: Env): Promise<Response> {
    const url = new URL(solicitud.url)

    if (esRutaDeLaApi(url.pathname)) {
      return conSeguridad(await reenviarALaApi(solicitud, url, env))
    }
    if (solicitud.method !== 'GET' && solicitud.method !== 'HEAD') {
      const rechazo = new Response(null, { status: 405, headers: { Allow: 'GET, HEAD' } })
      return conSeguridad(rechazo)
    }
    return conSeguridad(await env.ASSETS.fetch(solicitud))
  },
} satisfies ExportedHandler<Env>
