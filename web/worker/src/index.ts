/*
 * Worker de Cloudflare (T084, research.md R-01). Atiende todos los subdominios de la plataforma:
 *  - sirve la aplicación y sus activos;
 *  - enruta /api/* al backend (sin el prefijo /api, que los controladores no llevan), inyectando el anfitrión original (X-Forwarded-Host), el secreto de origen
 *    (X-Origin-Secret, nombre fijado en T032) y la IP del visitante (X-Visitor-IP, tomada de CF-Connecting-IP; T454), con el Host
 *    de BACKEND_URL (Render enruta por Host);
 *  - agrega Referrer-Policy y la política de seguridad de contenido a toda respuesta.
 *
 * No redirige: la corrección de subdominio con redirección está diferida (FR-042). La institución la determina el
 * backend por el anfitrión; el Worker no la conoce ni la valida.
 */

export interface Env {
  /** Activos de la aplicación (`[assets]` de wrangler.toml). En desarrollo (T144) no existen: sirve Vite. */
  ASSETS?: Fetcher
  /** Dirección del backend; se completa al desplegarlo (T138). */
  BACKEND_URL: string
  /** Secreto compartido con el backend (`Worker:SecretoOrigen`); se registra con `wrangler secret put`. */
  ORIGIN_SECRET: string
}

/** Nombre fijado por el backend en `ResolucionDeInstitucionMiddleware.EncabezadoDelSecreto`. */
const ENCABEZADO_DEL_SECRETO = 'X-Origin-Secret'
const ENCABEZADO_DEL_ANFITRION = 'X-Forwarded-Host'
/** IP del visitante según Cloudflare: se lee de aquí, pero no se reenvía con este nombre. */
const ENCABEZADO_DE_LA_IP_DE_CLOUDFLARE = 'CF-Connecting-IP'
/**
 * IP del visitante hacia el backend (T454, enmienda 24, R-227). Cloudflare sobrescribe CF-Connecting-IP con la IP del Worker en
 * las subsolicitudes hacia otra zona de Cloudflare (como la de Render), así que va en un encabezado propio, que el backend lee
 * solo con el secreto válido (`ResolucionDeInstitucionMiddleware.EncabezadoDeLaIp`).
 */
const ENCABEZADO_DE_LA_IP = 'X-Visitor-IP'

/** Imágenes solo del propio origen, de los logotipos (R-01, condición 5) y de blob:; sin scripts ni estilos en línea. */
const POLITICA_DE_CONTENIDO = [
  "default-src 'self'",
  "script-src 'self'",
  "style-src 'self'",
  // blob: solo aquí (P051): la vista previa del logotipo que la persona acaba de elegir.
  "img-src 'self' blob: https://static.mesadepartesvirtual.win",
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

  // El contrato publica la API bajo /api, pero los controladores no llevan ese prefijo: el Worker lo quita.
  const ruta = url.pathname.slice('/api'.length) || '/'
  const destino = new URL(ruta + url.search, env.BACKEND_URL)
  const saliente = new Request(destino, solicitud)
  // Los encabezados de confianza los fija el Worker: lo que envíe el visitante se descarta.
  saliente.headers.delete(ENCABEZADO_DEL_ANFITRION)
  saliente.headers.delete(ENCABEZADO_DEL_SECRETO)
  saliente.headers.delete(ENCABEZADO_DE_LA_IP)
  saliente.headers.delete(ENCABEZADO_DE_LA_IP_DE_CLOUDFLARE)
  // T454: Render enruta por Host, así que el de la solicitud saliente es el de BACKEND_URL; el subdominio va en X-Forwarded-Host.
  saliente.headers.delete('Host')
  saliente.headers.set(ENCABEZADO_DEL_ANFITRION, url.host)
  saliente.headers.set(ENCABEZADO_DEL_SECRETO, env.ORIGIN_SECRET)
  const ip = solicitud.headers.get(ENCABEZADO_DE_LA_IP_DE_CLOUDFLARE)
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
    if (env.ASSETS === undefined) {
      return conSeguridad(problema(404, 'no_encontrado', 'No encontramos lo que busca.'))
    }
    return conSeguridad(await env.ASSETS.fetch(solicitud))
  },
} satisfies ExportedHandler<Env>
