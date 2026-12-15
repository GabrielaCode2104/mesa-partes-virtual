/*
 * Configuración común de los scripts de k6 (T519). Todo llega por variables de entorno (`k6 run -e NOMBRE=valor` o el entorno del
 * sistema); ninguna clave está en el código y ninguna se imprime. Solo se usa dentro de k6, porque lee `__ENV`.
 *
 *   MPV_K6_URL_BASE      dirección de la institución. Local: la del Worker de Aspire (por defecto http://losandes.mpv.localhost:8787).
 *                        Demostración: https://<subdominio>.mesadepartesvirtual.win
 *   MPV_K6_URL_ALIVE     solo demostración: https://<servicio>.onrender.com/alive, para calentar Render antes de medir
 *   MPV_K6_TRAMITE       nombre del trámite gratuito que presentan las escrituras (por defecto «Constancia de matrícula»)
 *   MPV_K6_DNI, _CLAVE   cuenta de prueba del administrado, solo para las escrituras del estrés local
 *   MPV_K6_TOTP          clave base32 de su segundo factor, si lo tiene
 *   MPV_K6_MAX_USUARIOS  usuarios virtuales de lectura en la última etapa del estrés (por defecto 60)
 *   MPV_K6_SEGUNDOS      segundos por etapa del estrés (por defecto 40)
 */

/** Lectura pública (FR-332): p95 menor que 800 ms, p99 menor que 1500 ms, errores menores que 1 % y checks sobre 99 %. */
export const LIMITES_DE_LECTURA = { p95: 800, p99: 1500, errores: 0.01, checks: 0.99 }

/** Escritura: más holgada, porque cada envío toca la base de datos, el almacenamiento cifrado y el contador de expedientes. */
export const LIMITES_DE_ESCRITURA = { p95: 2500, p99: 5000, errores: 0.02, checks: 0.98 }

/** Los umbrales de k6 de un escenario con sus límites, sobre las métricas etiquetadas con el nombre del escenario. */
export function umbralesDe(escenario, limites) {
  return {
    [`http_req_duration{scenario:${escenario}}`]: [`p(95)<${limites.p95}`, `p(99)<${limites.p99}`],
    [`http_req_failed{scenario:${escenario}}`]: [`rate<${limites.errores}`],
    [`checks{scenario:${escenario}}`]: [`rate>${limites.checks}`],
  }
}

/**
 * Umbrales que siempre se cumplen: existen solo para que k6 incluya en el resumen las submétricas de cada etapa del estrés, y así
 * el informe pueda decir en qué etapa se cruzaron los límites reales (el punto de quiebre).
 */
export function umbralesDeEtapas(etapas) {
  const umbrales = {}
  for (const etapa of etapas) {
    umbrales[`http_req_duration{etapa:${etapa.id}}`] = ['max>=0']
    umbrales[`http_req_failed{etapa:${etapa.id}}`] = ['rate>=0']
  }
  return umbrales
}

/** Una dirección `*.localhost` se resuelve a 127.0.0.1 con la opción `hosts` de k6, porque su resolvedor no lo hace solo. */
export function hostsLocales(base) {
  const coincidencia = /^https?:\/\/([^/:]+)/.exec(base)
  return coincidencia !== null && coincidencia[1].endsWith('.localhost') ? { [coincidencia[1]]: '127.0.0.1' } : {}
}

/** Lee la configuración del entorno. */
export function leerConfig() {
  const base = (__ENV.MPV_K6_URL_BASE || 'http://losandes.mpv.localhost:8787').replace(/\/+$/, '')
  return {
    base,
    alive: __ENV.MPV_K6_URL_ALIVE || '',
    tramite: __ENV.MPV_K6_TRAMITE || 'Constancia de matrícula',
    dni: __ENV.MPV_K6_DNI || '',
    clave: __ENV.MPV_K6_CLAVE || '',
    totp: __ENV.MPV_K6_TOTP || '',
    maxUsuarios: Number(__ENV.MPV_K6_MAX_USUARIOS || 60),
    segundosPorEtapa: Number(__ENV.MPV_K6_SEGUNDOS || 40),
    hosts: hostsLocales(base),
    tieneCuenta: Boolean(__ENV.MPV_K6_DNI) && Boolean(__ENV.MPV_K6_CLAVE),
  }
}
