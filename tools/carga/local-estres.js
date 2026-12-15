/*
 * Prueba pesada y de estrés de k6 en local con Aspire (T519, FR-332, R-236). Sube usuarios virtuales por seis etapas hasta
 * MPV_K6_MAX_USUARIOS para encontrar el punto de quiebre, con dos escenarios al mismo tiempo.
 *
 *   lectura_publica          navegación sin sesión (institución, catálogo y detalle), umbral p95 < 800 ms
 *   escritura_presentacion   un cuarto de los usuarios presenta un trámite gratuito con PDF (borrador, adjunto y envío), con la
 *                            sesión de una cuenta de prueba. Se omite si faltan MPV_K6_DNI y MPV_K6_CLAVE.
 *
 * Crea borradores y expedientes reales en la base local: nunca se apunta a la demostración ni a producción. Con 60 usuarios y 40
 * segundos por etapa dura unos 4 minutos y cabe en una laptop de 16 GB junto con Aspire. Para una laptop justa, baje
 * MPV_K6_MAX_USUARIOS a 30.
 *
 * Desde la raíz del repositorio, con el stack de Aspire arriba y MPV_K6_DNI, MPV_K6_CLAVE (y MPV_K6_TOTP si la cuenta tiene segundo
 * factor) definidas en el entorno de la terminal, para que la clave no quede en la línea de comandos:
 *   k6 run tools/carga/local-estres.js
 * Sin la cuenta, corre solo la lectura.
 */
import { sleep } from 'k6'
import { hostsLocales, leerConfig, LIMITES_DE_ESCRITURA, LIMITES_DE_LECTURA, umbralesDe, umbralesDeEtapas } from './lib/config.js'
import { construirEtapas, escalonesDeK6, etapaEn } from './lib/etapas.js'
import { prepararSesion, presentarTramite } from './lib/escritura.js'
import { lecturaPublica } from './lib/lectura.js'
import { construirResumen } from './lib/resumen.js'

const cfg = leerConfig()
const SEGUNDOS_DE_BAJADA = 10

const ETAPAS_DE_LECTURA = construirEtapas({ maximo: cfg.maxUsuarios, segundosPorEtapa: cfg.segundosPorEtapa, prefijo: 'lectura' })
const ETAPAS_DE_ESCRITURA = construirEtapas({ maximo: Math.ceil(cfg.maxUsuarios / 4), segundosPorEtapa: cfg.segundosPorEtapa, prefijo: 'escritura' })

const escenarios = {
  lectura_publica: {
    executor: 'ramping-vus',
    startVUs: 0,
    stages: escalonesDeK6(ETAPAS_DE_LECTURA, SEGUNDOS_DE_BAJADA),
    gracefulRampDown: '10s',
    exec: 'lectura',
  },
}
let umbrales = { ...umbralesDe('lectura_publica', LIMITES_DE_LECTURA), ...umbralesDeEtapas(ETAPAS_DE_LECTURA) }
if (cfg.tieneCuenta) {
  escenarios.escritura_presentacion = {
    executor: 'ramping-vus',
    startVUs: 0,
    stages: escalonesDeK6(ETAPAS_DE_ESCRITURA, SEGUNDOS_DE_BAJADA),
    gracefulRampDown: '10s',
    exec: 'escritura',
  }
  umbrales = { ...umbrales, ...umbralesDe('escritura_presentacion', LIMITES_DE_ESCRITURA), ...umbralesDeEtapas(ETAPAS_DE_ESCRITURA) }
}

export const options = {
  scenarios: escenarios,
  thresholds: umbrales,
  hosts: hostsLocales(cfg.base),
  setupTimeout: '60s',
  summaryTrendStats: ['avg', 'min', 'med', 'max', 'p(90)', 'p(95)', 'p(99)'],
}

export function setup() {
  return { inicio: Date.now(), sesion: cfg.tieneCuenta ? prepararSesion(cfg) : null }
}

/** Las solicitudes se etiquetan con la etapa para que el resumen diga en cuál se cruzó un umbral. */
function etapaActual(datos, etapas) {
  return etapaEn(Date.now() - datos.inicio, etapas)
}

export function lectura(datos) {
  lecturaPublica(cfg, { etapa: etapaActual(datos, ETAPAS_DE_LECTURA) }, false)
  sleep(0.2 + Math.random() * 0.6)
}

export function escritura(datos) {
  presentarTramite(cfg, datos.sesion, { etapa: etapaActual(datos, ETAPAS_DE_ESCRITURA) })
  sleep(1 + Math.random())
}

export function handleSummary(datos) {
  const marca = new Date().toISOString().replace(/[:.]/g, '-')
  const notas = [
    `Dirección probada ${cfg.base}. Máximo ${cfg.maxUsuarios} usuarios virtuales de lectura en seis etapas de ${cfg.segundosPorEtapa} segundos.`,
    cfg.tieneCuenta
      ? 'Escrituras activas con una sola sesión compartida (el inicio de sesión tiene un límite de 10 por minuto por IP e institución).'
      : 'Escrituras omitidas porque faltan MPV_K6_DNI y MPV_K6_CLAVE.',
    'El punto de quiebre es la primera etapa en que se pierde un límite de lectura (p95 800 ms, p99 1500 ms o errores sobre 1 %). Las etapas de escritura usan p95 2500 ms, p99 5000 ms y errores sobre 2 %.',
  ]
  // Cada grupo de etapas lleva sus propios límites, y el informe da un punto de quiebre por grupo.
  const etapas = [
    ...ETAPAS_DE_LECTURA.map((etapa) => ({ ...etapa, limites: LIMITES_DE_LECTURA })),
    ...(cfg.tieneCuenta ? ETAPAS_DE_ESCRITURA.map((etapa) => ({ ...etapa, limites: LIMITES_DE_ESCRITURA })) : []),
  ]
  return construirResumen(datos, {
    titulo: 'Prueba de estrés local, lectura y escritura',
    carpeta: 'docs/evidencias/k6/',
    nombre: `estres-local-${marca}`,
    etapas,
    limites: LIMITES_DE_LECTURA,
    notas,
  })
}
