/*
 * Lectura pública de la institución (T519): lo que hace una persona sin sesión al consultar el TUPA. Sin credenciales y sin
 * escrituras, así que sirve igual contra el stack local y contra la demostración en Render. Solo se usa dentro de k6.
 */
import http from 'k6/http'
import { check } from 'k6'
import { Counter } from 'k6/metrics'

/** Respuestas de una protección de borde (Cloudflare) en lugar de las de la aplicación. No se evaden: se cuentan y se documentan. */
export const bloqueosDeBorde = new Counter('bloqueos_de_borde')

/** Una respuesta es un bloqueo de borde si Cloudflare la marcó como desafío o es su página HTML de bloqueo. */
export function esBloqueoDeBorde(respuesta) {
  if (respuesta.headers['Cf-Mitigated'] !== undefined) {
    return true
  }
  const esHtml = String(respuesta.headers['Content-Type'] || '').includes('text/html')
  return [403, 429, 503].includes(respuesta.status) && esHtml && /cloudflare|just a moment|attention required/i.test(String(respuesta.body))
}

const CABECERAS = { Accept: 'application/json' }
let identificadores = []

/** Los bloqueos de borde de la iteración en curso. */
let bloqueosDeLaIteracion = 0

function pedir(url, nombre, etiquetas) {
  const respuesta = http.get(url, { headers: CABECERAS, tags: { ...etiquetas, name: nombre } })
  if (esBloqueoDeBorde(respuesta)) {
    bloqueosDeBorde.add(1)
    bloqueosDeLaIteracion++
  }
  return respuesta
}

/**
 * Una iteración de lectura: la institución, el catálogo, el detalle de un trámite al azar y, si `incluirPortada`, la página de
 * inicio. `etiquetas` marca cada solicitud (por ejemplo la etapa del estrés). Devuelve cuántas respuestas fueron bloqueos de borde.
 */
export function lecturaPublica(cfg, etiquetas, incluirPortada) {
  bloqueosDeLaIteracion = 0
  const institucion = pedir(`${cfg.base}/api/institucion/actual`, 'GET /api/institucion/actual', etiquetas)
  check(institucion, { 'institución 200': (r) => r.status === 200 }, etiquetas)

  const catalogo = pedir(`${cfg.base}/api/tramites`, 'GET /api/tramites', etiquetas)
  const tramites = catalogo.status === 200 ? catalogo.json('tramites') : null
  check(catalogo, { 'catálogo 200 con trámites': (r) => r.status === 200 && Array.isArray(tramites) && tramites.length > 0 }, etiquetas)
  if (Array.isArray(tramites) && tramites.length > 0) {
    identificadores = tramites.map((tramite) => tramite.id)
  }

  if (identificadores.length > 0) {
    const id = identificadores[Math.floor(Math.random() * identificadores.length)]
    const detalle = pedir(`${cfg.base}/api/tramites/${id}`, 'GET /api/tramites/{id}', etiquetas)
    check(detalle, { 'detalle 200': (r) => r.status === 200 }, etiquetas)
  }

  if (incluirPortada) {
    const portada = pedir(`${cfg.base}/`, 'GET /', etiquetas)
    check(portada, { 'portada 200': (r) => r.status === 200 }, etiquetas)
  }
  return bloqueosDeLaIteracion
}
