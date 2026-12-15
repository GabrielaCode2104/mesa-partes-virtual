/*
 * Prueba moderada de k6 contra la demostración en Render (T519, FR-332, R-236). Solo lectura, sin credenciales y sin escrituras, con
 * pocos usuarios virtuales (máximo 5) y poca duración (70 segundos). El servicio gratuito de Render se duerme sin tráfico, así que
 * antes de medir se lo despierta con `/alive` hasta que responde `Healthy`.
 *
 * Si Cloudflare bloquea el tráfico de k6 (desafío o página de bloqueo), la prueba NO lo evade: cuenta los bloqueos, se detiene al
 * quinto y el informe lo deja anotado. Eso es un resultado, no un error de la prueba.
 *
 * Desde la raíz del repositorio:
 *   k6 run -e MPV_K6_URL_BASE=https://<subdominio>.mesadepartesvirtual.win -e MPV_K6_URL_ALIVE=https://<servicio>.onrender.com/alive tools/carga/demo-render.js
 * Sin MPV_K6_URL_ALIVE, el calentamiento usa `<MPV_K6_URL_BASE>/api/institucion/actual`.
 */
import http from 'k6/http'
import exec from 'k6/execution'
import { sleep } from 'k6'
import { Counter } from 'k6/metrics'
import { leerConfig, LIMITES_DE_LECTURA, umbralesDe } from './lib/config.js'
import { bloqueosDeBorde, esBloqueoDeBorde, lecturaPublica } from './lib/lectura.js'
import { construirResumen } from './lib/resumen.js'

const cfg = leerConfig()
const ESCENARIO = 'lectura_publica'
const BLOQUEOS_PARA_DETENER = 5
const INTENTOS_DE_CALENTAMIENTO = 12
const SEGUNDOS_ENTRE_INTENTOS = 5

/** Los bloqueos que vio este usuario virtual (cada uno tiene su propia copia del módulo). */
let bloqueosDeEsteUsuario = 0

/** Los intentos que hizo el calentamiento (se informan en el resumen). */
const intentosDeCalentamiento = new Counter('intentos_de_calentamiento')

export const options = {
  scenarios: {
    [ESCENARIO]: {
      executor: 'ramping-vus',
      startVUs: 0,
      stages: [
        { duration: '10s', target: 2 },
        { duration: '20s', target: 2 },
        { duration: '10s', target: 5 },
        { duration: '20s', target: 5 },
        { duration: '10s', target: 0 },
      ],
      gracefulRampDown: '5s',
      exec: 'lectura',
    },
  },
  thresholds: { ...umbralesDe(ESCENARIO, LIMITES_DE_LECTURA), bloqueos_de_borde: ['count<1'] },
  // Render gratuito tarda en despertar, y el calentamiento puede necesitar 12 intentos de 5 segundos.
  setupTimeout: '180s',
  summaryTrendStats: ['avg', 'min', 'med', 'max', 'p(90)', 'p(95)', 'p(99)'],
}

/** Despierta el servicio: pide la dirección de calentamiento hasta recibir 200 (y `Healthy` si es `/alive`). */
export function setup() {
  if (cfg.base.includes('localhost') || cfg.base.includes('127.0.0.1')) {
    exec.test.abort('Esta prueba es para la demostración. Defina MPV_K6_URL_BASE con la dirección pública de la institución.')
  }
  const direccion = cfg.alive !== '' ? cfg.alive : `${cfg.base}/api/institucion/actual`
  for (let intento = 1; intento <= INTENTOS_DE_CALENTAMIENTO; intento++) {
    intentosDeCalentamiento.add(1)
    const respuesta = http.get(direccion, { timeout: '30s', tags: { name: 'calentamiento' } })
    if (esBloqueoDeBorde(respuesta)) {
      bloqueosDeBorde.add(1)
      exec.test.abort('Cloudflare bloqueó el tráfico de k6 durante el calentamiento. No se evade: se documenta el bloqueo.')
    }
    const sano = respuesta.status === 200 && (cfg.alive === '' || String(respuesta.body).includes('Healthy'))
    if (sano) {
      return { calentado: true, intentos: intento }
    }
    sleep(SEGUNDOS_ENTRE_INTENTOS)
  }
  exec.test.abort(`El servicio no respondió sano tras ${INTENTOS_DE_CALENTAMIENTO} intentos de calentamiento.`)
}

export function lectura() {
  bloqueosDeEsteUsuario += lecturaPublica(cfg, {}, true)
  if (bloqueosDeEsteUsuario >= BLOQUEOS_PARA_DETENER) {
    exec.test.abort('Cloudflare bloqueó el tráfico de k6 cinco veces. No se evade: se detiene la prueba y se documenta el bloqueo.')
  }
  sleep(1 + Math.random())
}

export function handleSummary(datos) {
  const marca = new Date().toISOString().replace(/[:.]/g, '-')
  const bloqueos = datos.metrics.bloqueos_de_borde?.values?.count ?? 0
  const notas = [
    `Dirección probada ${cfg.base}. Hasta 5 usuarios virtuales durante 70 segundos, solo lectura, sin credenciales y con calentamiento previo.`,
    `Intentos de calentamiento ${datos.metrics.intentos_de_calentamiento?.values?.count ?? 0}. El primer acceso a Render gratuito puede tardar decenas de segundos y no cuenta en las métricas del escenario.`,
    bloqueos > 0
      ? `Cloudflare bloqueó ${bloqueos} solicitud(es) de k6. No se evadió el bloqueo. Con un bloqueo, esta prueba no mide a la aplicación y debe repetirse desde otra red o con la autorización de quien administra la zona.`
      : 'No se detectaron bloqueos de Cloudflare.',
  ]
  return construirResumen(datos, {
    titulo: 'Prueba moderada de lectura contra la demostración en Render',
    carpeta: 'docs/evidencias/k6/',
    nombre: `demo-render-${marca}`,
    limites: LIMITES_DE_LECTURA,
    notas,
  })
}
