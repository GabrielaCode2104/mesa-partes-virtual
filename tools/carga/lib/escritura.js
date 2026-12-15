/*
 * Escritura sobre datos de prueba (T519), solo para el estrés local: inicia una sesión y presenta un trámite gratuito. Crea
 * borradores y expedientes reales en la base de datos del stack local, así que nunca se apunta a la demostración ni a producción.
 * Solo se usa dentro de k6.
 */
import http from 'k6/http'
import { check, fail } from 'k6'
import crypto from 'k6/crypto'
import { codigoTotp } from './totp.js'

const COOKIE = '__Host-mpv_sesion'

/** Un PDF mínimo: la API reconoce el formato por sus primeros bytes. */
const PDF = '%PDF-1.7\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n'

/** Firma HMAC-SHA1 con `k6/crypto`, que trabaja con ArrayBuffer. */
function hmacSha1(clave, mensaje) {
  return new Uint8Array(crypto.hmac('sha1', clave.buffer, mensaje.buffer, 'binary'))
}

function uuid() {
  return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, (letra) => {
    const aleatorio = Math.floor(Math.random() * 16)
    return (letra === 'x' ? aleatorio : (aleatorio & 0x3) | 0x8).toString(16)
  })
}

/** Las cabeceras de una escritura con la sesión; la cookie `__Host-` es `Secure` y el contenedor de k6 no la manda por http. */
function cabeceras(sesion, extra) {
  return { 'X-Requested-With': 'mpv', Cookie: `${COOKIE}=${sesion.cookie}`, ...extra }
}

/**
 * Inicia sesión una sola vez (en `setup`) y devuelve la cookie y el trámite gratuito de la prueba. El inicio de sesión tiene un
 * límite de 10 por minuto por IP e institución, y k6 sale de una sola IP: por eso los usuarios virtuales comparten esta sesión.
 * Los mensajes de error no incluyen ningún dato de la cuenta.
 */
export function prepararSesion(cfg) {
  const inicio = http.post(`${cfg.base}/api/auth/iniciar-sesion`, JSON.stringify({ dni: cfg.dni, contrasena: cfg.clave }), {
    headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'mpv' },
    tags: { name: 'setup iniciar-sesion' },
  })
  if (inicio.status !== 200) {
    fail(`No se pudo iniciar sesión con la cuenta de prueba (estado HTTP ${inicio.status}). Revise MPV_K6_DNI y MPV_K6_CLAVE.`)
  }
  let cookie = inicio.cookies[COOKIE]?.[0]?.value
  const estado = inicio.json('estado')

  if (estado === 'pendiente_segundo_factor') {
    if (cfg.totp === '') {
      fail('La cuenta de prueba pide el segundo factor y falta MPV_K6_TOTP.')
    }
    const verificacion = http.post(`${cfg.base}/api/auth/segundo-factor`, JSON.stringify({ codigo: codigoTotp(cfg.totp, Date.now(), hmacSha1) }), {
      headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'mpv', Cookie: `${COOKIE}=${cookie}` },
      tags: { name: 'setup segundo-factor' },
    })
    if (verificacion.status !== 200) {
      fail(`No se pudo verificar el segundo factor (estado HTTP ${verificacion.status}).`)
    }
    cookie = verificacion.cookies[COOKIE]?.[0]?.value ?? cookie
  } else if (estado !== 'activa') {
    fail(`La sesión de la cuenta de prueba quedó en el estado «${estado}», y la prueba necesita una sesión activa.`)
  }
  if (cookie === undefined) {
    fail('La API no devolvió la cookie de sesión.')
  }

  const catalogo = http.get(`${cfg.base}/api/tramites`, { tags: { name: 'setup catálogo' } })
  const tramite = (catalogo.json('tramites') || []).find((candidato) => candidato.nombre.startsWith(cfg.tramite))
  if (tramite === undefined) {
    fail(`No hay un trámite activo que empiece por «${cfg.tramite}» (MPV_K6_TRAMITE).`)
  }
  return { cookie, tramiteId: tramite.id }
}

/**
 * Una presentación completa: crea el borrador, adjunta un PDF por cada requisito que pide documento y lo envía con la declaración.
 * El trámite debe ser gratuito para pasar directo a revisión.
 */
export function presentarTramite(cfg, sesion, etiquetas) {
  const borrador = http.post(
    `${cfg.base}/api/presentaciones/borradores`,
    JSON.stringify({ tramiteId: sesion.tramiteId, paraQuien: 'propio', condicionPropia: { situacion: 'exalumno', anioEgreso: 2019 } }),
    { headers: cabeceras(sesion, { 'Content-Type': 'application/json' }), tags: { ...etiquetas, name: 'POST /api/presentaciones/borradores' } },
  )
  if (!check(borrador, { 'borrador 201': (r) => r.status === 201 }, etiquetas)) {
    return
  }
  const datos = borrador.json()

  for (const requisito of (datos.requisitos || []).filter((candidato) => candidato.modalidad === 'adjuntar')) {
    const subida = http.post(
      `${cfg.base}/api/presentaciones/borradores/${datos.id}/adjuntos`,
      { archivo: http.file(PDF, 'solicitud.pdf', 'application/pdf'), requisitoId: requisito.id },
      { headers: cabeceras(sesion, {}), tags: { ...etiquetas, name: 'POST /api/presentaciones/borradores/{id}/adjuntos' } },
    )
    if (!check(subida, { 'adjunto 201': (r) => r.status === 201 }, etiquetas)) {
      return
    }
  }

  const enviado = http.post(`${cfg.base}/api/presentaciones/borradores/${datos.id}/enviar`, JSON.stringify({ declaracionDeVeracidad: true }), {
    headers: cabeceras(sesion, { 'Content-Type': 'application/json', 'Idempotency-Key': uuid() }),
    tags: { ...etiquetas, name: 'POST /api/presentaciones/borradores/{id}/enviar' },
  })
  check(enviado, { 'envío 201': (r) => r.status === 201 }, etiquetas)
}
