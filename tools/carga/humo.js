/*
 * Prueba de humo de k6 (T519, FR-332): un usuario virtual lee la institución, el catálogo y el detalle durante 20 segundos. Sirve
 * para comprobar que el script, la dirección y los umbrales funcionan antes de una prueba más pesada. Solo lectura y sin credenciales.
 *
 * Desde la raíz del repositorio, con el stack de Aspire arriba (el resumen se guarda en docs/evidencias/k6/):
 *   k6 run tools/carga/humo.js
 * Contra otra dirección:
 *   k6 run -e MPV_K6_URL_BASE=https://<subdominio>.mesadepartesvirtual.win tools/carga/humo.js
 */
import { sleep } from 'k6'
import { hostsLocales, leerConfig, LIMITES_DE_LECTURA, umbralesDe } from './lib/config.js'
import { lecturaPublica } from './lib/lectura.js'
import { construirResumen } from './lib/resumen.js'

const cfg = leerConfig()
const ESCENARIO = 'lectura_publica'

export const options = {
  scenarios: { [ESCENARIO]: { executor: 'constant-vus', vus: 1, duration: '20s', exec: 'lectura' } },
  thresholds: umbralesDe(ESCENARIO, LIMITES_DE_LECTURA),
  hosts: hostsLocales(cfg.base),
  summaryTrendStats: ['avg', 'min', 'med', 'max', 'p(90)', 'p(95)', 'p(99)'],
}

export function lectura() {
  // La portada la sirve Vite en local y el Worker en producción; el Worker de desarrollo no tiene activos, así que se pide solo
  // cuando la dirección no es la del Worker local.
  lecturaPublica(cfg, {}, !cfg.base.endsWith(':8787'))
  sleep(0.5 + Math.random())
}

export function handleSummary(datos) {
  const marca = new Date().toISOString().replace(/[:.]/g, '-')
  return construirResumen(datos, {
    titulo: 'Prueba de humo, lectura pública',
    carpeta: 'docs/evidencias/k6/',
    nombre: `humo-${marca}`,
    limites: LIMITES_DE_LECTURA,
    notas: [`Dirección probada ${cfg.base}. Un usuario virtual durante 20 segundos, solo lectura y sin credenciales.`],
  })
}
