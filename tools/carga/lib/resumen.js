/*
 * Generador del resumen de las pruebas de k6 (T519, FR-333). Código propio y puro: no importa nada, ni de k6 ni de internet, para
 * probarlo con node:test y para que el HTML se abra sin conexión. `handleSummary` de cada script lo llama con el objeto `data` de k6.
 *
 * Nunca se copia `data` completo: lleva `setup_data` (la sesión de la cuenta de prueba) y las opciones. Solo se leen las métricas.
 */

/** Los umbrales de etapa solo existen para que k6 incluya sus submétricas en el resumen; no son criterios y no se listan. */
const PREFIJO_DE_ETAPA = '{etapa:'

const METRICAS_CLAVE = ['http_req_duration', 'http_req_waiting', 'http_req_failed', 'http_reqs', 'checks', 'iterations', 'vus_max', 'data_received']
const ESTADISTICAS = ['avg', 'min', 'med', 'max', 'p(90)', 'p(95)', 'p(99)', 'rate', 'count', 'value']

/** Escapa el texto que va dentro del HTML (y de sus atributos). */
function esc(texto) {
  return String(texto)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;')
}

function valorDe(datos, metrica, estadistica) {
  return datos.metrics?.[metrica]?.values?.[estadistica]
}

/** Cada umbral declarado en el script, con la métrica a la que pertenece y si se cumplió. Omite los de etapa. */
export function umbralesDe(datos) {
  const umbrales = []
  for (const [metrica, contenido] of Object.entries(datos.metrics ?? {})) {
    if (metrica.includes(PREFIJO_DE_ETAPA)) {
      continue
    }
    for (const [expresion, resultado] of Object.entries(contenido.thresholds ?? {})) {
      umbrales.push({ metrica, expresion, cumple: typeof resultado === 'object' ? resultado.ok === true : resultado === true })
    }
  }
  return umbrales
}

/**
 * Una fila por etapa de la prueba de estrés con su p95, su p99 y su tasa de error, y si cumple los límites. Una etapa sin
 * solicitudes (la prueba terminó antes) queda con todo indefinido.
 */
export function evaluarEtapas(datos, etapas, limites) {
  return etapas.map((etapa) => {
    const p95 = valorDe(datos, `http_req_duration{etapa:${etapa.id}}`, 'p(95)')
    const p99 = valorDe(datos, `http_req_duration{etapa:${etapa.id}}`, 'p(99)')
    const errores = valorDe(datos, `http_req_failed{etapa:${etapa.id}}`, 'rate')
    if (p95 === undefined || p99 === undefined || errores === undefined) {
      return { id: etapa.id, usuarios: etapa.usuarios, p95: undefined, p99: undefined, errores: undefined, cumple: undefined }
    }
    const propios = etapa.limites ?? limites
    return { id: etapa.id, usuarios: etapa.usuarios, p95, p99, errores, cumple: p95 <= propios.p95 && p99 <= propios.p99 && errores <= propios.errores }
  })
}

/** La primera etapa que deja de cumplir los límites, o null si todas cumplen (o no hay datos). */
export function puntoDeQuiebre(filas) {
  return filas.find((fila) => fila.cumple === false) ?? null
}

/**
 * El punto de quiebre de cada grupo de etapas (el texto antes del primer guion del identificador, por ejemplo `lectura` y
 * `escritura`). Un grupo sin ninguna etapa fallida queda con `id` y `usuarios` nulos.
 */
export function puntosDeQuiebre(filas) {
  const grupos = []
  for (const fila of filas) {
    const grupo = fila.id.split('-')[0]
    if (!grupos.includes(grupo)) {
      grupos.push(grupo)
    }
  }
  return grupos.map((grupo) => {
    const quiebre = puntoDeQuiebre(filas.filter((fila) => fila.id.split('-')[0] === grupo))
    return { grupo, id: quiebre?.id ?? null, usuarios: quiebre?.usuarios ?? null }
  })
}

function metricasClave(datos) {
  const salida = {}
  for (const metrica of METRICAS_CLAVE) {
    const valores = datos.metrics?.[metrica]?.values
    if (valores === undefined) {
      continue
    }
    salida[metrica] = Object.fromEntries(Object.entries(valores).filter(([estadistica]) => ESTADISTICAS.includes(estadistica)))
  }
  return salida
}

function numero(valor, decimales = 1) {
  return valor === undefined || valor === null || Number.isNaN(valor) ? '—' : Number(valor).toFixed(decimales)
}

function porcentaje(valor) {
  return valor === undefined ? '—' : `${(valor * 100).toFixed(2)} %`
}

function etiquetaDeEstado(cumple) {
  return cumple === true ? '<strong class="ok">Cumple</strong>' : cumple === false ? '<strong class="mal">No cumple</strong>' : 'Sin datos'
}

function tabla(encabezados, filas) {
  const cabecera = encabezados.map((texto) => `<th>${esc(texto)}</th>`).join('')
  const cuerpo = filas.map((fila) => `<tr>${fila.map((celda) => `<td>${celda}</td>`).join('')}</tr>`).join('\n')
  return `<table><thead><tr>${cabecera}</tr></thead><tbody>\n${cuerpo}\n</tbody></table>`
}

function construirHtml(informe) {
  const { titulo, generadoEn, duracionSegundos, umbrales, etapas, puntosDeQuiebre: quiebres, metricas, notas } = informe
  const secciones = []

  secciones.push(
    `<h2>Umbrales</h2>${
      umbrales.length === 0
        ? '<p>El script no declaró umbrales.</p>'
        : tabla(
            ['Métrica', 'Umbral', 'Valor medido', 'Resultado'],
            umbrales.map((u) => [esc(u.metrica), `<code>${esc(u.expresion)}</code>`, esc(u.medido), etiquetaDeEstado(u.cumple)]),
          )
    }`,
  )

  if (etapas.length > 0) {
    secciones.push(
      `<h2>Etapas de la prueba de estrés</h2>${tabla(
        ['Etapa', 'Usuarios virtuales', 'p95 (ms)', 'p99 (ms)', 'Errores', 'Resultado'],
        etapas.map((e) => [esc(e.id), esc(e.usuarios), numero(e.p95), numero(e.p99), porcentaje(e.errores), etiquetaDeEstado(e.cumple)]),
      )}<h3>Punto de quiebre</h3><ul>${quiebres
        .map((q) =>
          q.id === null
            ? `<li><strong>${esc(q.grupo)}</strong> ninguna etapa dejó de cumplir los límites, así que el punto de quiebre está por encima de la carga máxima probada.</li>`
            : `<li><strong>${esc(q.grupo)}</strong> la primera etapa que deja de cumplir los límites es <strong>${esc(q.id)}</strong>, con <strong>${esc(q.usuarios)}</strong> usuarios virtuales.</li>`,
        )
        .join('')}</ul>`,
    )
  }

  const filasDeMetricas = Object.entries(metricas).map(([metrica, valores]) => [
    esc(metrica),
    esc(
      Object.entries(valores)
        .map(([estadistica, valor]) => `${estadistica} = ${numero(valor, 3)}`)
        .join(' · '),
    ),
  ])
  secciones.push(`<h2>Métricas principales</h2>${tabla(['Métrica', 'Valores'], filasDeMetricas)}`)

  if (notas.length > 0) {
    secciones.push(`<h2>Notas</h2><ul>${notas.map((nota) => `<li>${esc(nota)}</li>`).join('')}</ul>`)
  }

  return `<!DOCTYPE html>
<html lang="es">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>${esc(titulo)}</title>
<style>
body { font-family: Georgia, serif; margin: 2rem auto; max-width: 62rem; padding: 0 1rem; color: #2b2118; background: #fbf7ef; line-height: 1.5; }
h1 { font-size: 1.6rem; } h2 { font-size: 1.25rem; margin-top: 2rem; border-bottom: 1px solid #d8cdb8; padding-bottom: .25rem; }
table { border-collapse: collapse; width: 100%; margin: .5rem 0; } th, td { border: 1px solid #d8cdb8; padding: .35rem .6rem; text-align: left; vertical-align: top; }
th { background: #efe6d3; } code { background: #efe6d3; padding: 0 .25rem; } .ok { color: #1d6b32; } .mal { color: #a11a1a; } .meta { color: #6b5d4b; }
</style>
</head>
<body>
<h1>${esc(titulo)}</h1>
<p class="meta">Generado el ${esc(generadoEn)}. Duración ${numero(duracionSegundos)} s. Resultado general: ${informe.cumpleTodosLosUmbrales ? '<strong class="ok">todos los umbrales se cumplen</strong>' : '<strong class="mal">hay umbrales que no se cumplen</strong>'}.</p>
${secciones.join('\n')}
</body>
</html>
`
}

/** El valor que se midió para el umbral, según la estadística de su expresión (por ejemplo `p(95)<800` lee `p(95)`). */
function medidoDe(datos, metrica, expresion) {
  const estadistica = /^(p\(\d+(?:\.\d+)?\)|avg|min|med|max|rate|count|value)/.exec(expresion)?.[1]
  const valor = estadistica === undefined ? undefined : valorDe(datos, metrica, estadistica)
  if (valor === undefined) {
    return '—'
  }
  return estadistica === 'rate' ? porcentaje(valor) : `${estadistica} = ${numero(valor, 2)}`
}

/**
 * Lo que devuelve `handleSummary`. Opciones: `titulo`, `carpeta` (con barra final, puede ser vacía), `nombre` (sin extensión),
 * `etapas` (lista de `{ id, usuarios }`), `limites` (`{ p95, p99, errores }` de las etapas) y `notas` (textos libres).
 */
export function construirResumen(datos, opciones) {
  const { titulo, carpeta, nombre, etapas = [], limites, notas = [] } = opciones
  const umbrales = umbralesDe(datos).map((u) => ({ ...u, medido: medidoDe(datos, u.metrica, u.expresion) }))
  const filasDeEtapas = evaluarEtapas(datos, etapas, limites)
  const informe = {
    titulo,
    generadoEn: new Date().toISOString(),
    duracionSegundos: datos.state?.testRunDurationMs === undefined ? undefined : datos.state.testRunDurationMs / 1000,
    cumpleTodosLosUmbrales: umbrales.every((u) => u.cumple),
    umbrales,
    etapas: filasDeEtapas,
    puntoDeQuiebre: puntoDeQuiebre(filasDeEtapas),
    puntosDeQuiebre: puntosDeQuiebre(filasDeEtapas),
    metricas: metricasClave(datos),
    notas,
  }
  const resumenEnPantalla = [
    `${titulo}`,
    ...umbrales.map((u) => `  ${u.cumple ? 'cumple   ' : 'NO CUMPLE'}  ${u.metrica}  ${u.expresion}  (${u.medido})`),
    ...informe.puntosDeQuiebre.map((q) => `  Punto de quiebre de ${q.grupo}: ${q.id === null ? 'no se alcanzó' : `${q.id} con ${q.usuarios} usuarios virtuales`}`),
    ...notas.map((nota) => `  Nota: ${nota}`),
    '',
  ].join('\n')
  return {
    [`${carpeta}${nombre}.json`]: `${JSON.stringify(informe, null, 2)}\n`,
    [`${carpeta}${nombre}.html`]: construirHtml(informe),
    stdout: resumenEnPantalla,
  }
}
