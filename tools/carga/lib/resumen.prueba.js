/*
 * Pruebas del generador del resumen de k6 (T519, FR-333). Se corren con `node --test "tools/carga/lib/*.prueba.js"` (sin k6).
 */
import assert from 'node:assert/strict'
import { test } from 'node:test'
import { construirResumen, evaluarEtapas, puntoDeQuiebre, puntosDeQuiebre, umbralesDe } from './resumen.js'

const LIMITES = { p95: 800, p99: 1500, errores: 0.01 }

/** Un `data` de handleSummary reducido, con lo que el generador lee. `setup_data` lleva un secreto que nunca debe salir. */
function datos() {
  return {
    state: { testRunDurationMs: 70_000 },
    setup_data: { cookie: 'SECRETO-DE-SESION', tramiteId: 'abc' },
    metrics: {
      http_req_duration: { type: 'trend', values: { avg: 120.5, min: 4, med: 90, max: 3100, 'p(90)': 400, 'p(95)': 700, 'p(99)': 1400 } },
      http_req_failed: { type: 'rate', values: { rate: 0.004, passes: 4, fails: 996 } },
      checks: { type: 'rate', values: { rate: 0.995, passes: 995, fails: 5 } },
      http_reqs: { type: 'counter', values: { count: 1000, rate: 14.2 } },
      iterations: { type: 'counter', values: { count: 250, rate: 3.5 } },
      vus_max: { type: 'gauge', values: { value: 5, min: 5, max: 5 } },
      'http_req_duration{scenario:lectura_publica}': {
        type: 'trend',
        values: { 'p(95)': 700, 'p(99)': 1400 },
        thresholds: { 'p(95)<800': { ok: true }, 'p(99)<1500': { ok: true } },
      },
      'http_req_failed{scenario:lectura_publica}': { type: 'rate', values: { rate: 0.02 }, thresholds: { 'rate<0.01': { ok: false } } },
      'http_req_duration{etapa:lectura-1}': { type: 'trend', values: { 'p(95)': 120, 'p(99)': 300 }, thresholds: { 'max>=0': { ok: true } } },
      'http_req_failed{etapa:lectura-1}': { type: 'rate', values: { rate: 0 }, thresholds: { 'rate>=0': { ok: true } } },
      'http_req_duration{etapa:lectura-2}': { type: 'trend', values: { 'p(95)': 950, 'p(99)': 1200 }, thresholds: { 'max>=0': { ok: true } } },
      'http_req_failed{etapa:lectura-2}': { type: 'rate', values: { rate: 0 }, thresholds: { 'rate>=0': { ok: true } } },
      'http_req_duration{etapa:lectura-3}': { type: 'trend', values: { 'p(95)': 2000, 'p(99)': 4000 }, thresholds: { 'max>=0': { ok: true } } },
      'http_req_failed{etapa:lectura-3}': { type: 'rate', values: { rate: 0.2 }, thresholds: { 'rate>=0': { ok: true } } },
    },
  }
}

const ETAPAS = [
  { id: 'lectura-1', usuarios: 5 },
  { id: 'lectura-2', usuarios: 15 },
  { id: 'lectura-3', usuarios: 30 },
  { id: 'lectura-4', usuarios: 60 },
]

test('umbralesDe lista cada umbral con su métrica y si se cumplió, sin los de etapa', () => {
  const umbrales = umbralesDe(datos())
  assert.deepEqual(
    umbrales.map((u) => [u.metrica, u.expresion, u.cumple]),
    [
      ['http_req_duration{scenario:lectura_publica}', 'p(95)<800', true],
      ['http_req_duration{scenario:lectura_publica}', 'p(99)<1500', true],
      ['http_req_failed{scenario:lectura_publica}', 'rate<0.01', false],
    ],
  )
})

test('evaluarEtapas calcula p95, p99 y errores por etapa y si cumple los límites', () => {
  const filas = evaluarEtapas(datos(), ETAPAS, LIMITES)
  assert.deepEqual(
    filas.map((f) => [f.id, f.p95, f.p99, f.errores, f.cumple]),
    [
      ['lectura-1', 120, 300, 0, true],
      ['lectura-2', 950, 1200, 0, false],
      ['lectura-3', 2000, 4000, 0.2, false],
      ['lectura-4', undefined, undefined, undefined, undefined],
    ],
  )
})

test('el punto de quiebre es la primera etapa que no cumple', () => {
  const quiebre = puntoDeQuiebre(evaluarEtapas(datos(), ETAPAS, LIMITES))
  assert.equal(quiebre.id, 'lectura-2')
  assert.equal(quiebre.usuarios, 15)
})

test('sin etapas fallidas no hay punto de quiebre', () => {
  assert.equal(puntoDeQuiebre([{ id: 'a', usuarios: 1, cumple: true }, { id: 'b', usuarios: 2, cumple: undefined }]), null)
})

test('construirResumen entrega el JSON y el HTML en las rutas pedidas', () => {
  const salida = construirResumen(datos(), { titulo: 'Prueba de humo', carpeta: 'docs/evidencias/k6/', nombre: 'humo', etapas: ETAPAS, limites: LIMITES })
  assert.deepEqual(Object.keys(salida).sort(), ['docs/evidencias/k6/humo.html', 'docs/evidencias/k6/humo.json', 'stdout'])
  const json = JSON.parse(salida['docs/evidencias/k6/humo.json'])
  assert.equal(json.titulo, 'Prueba de humo')
  assert.equal(json.puntoDeQuiebre.id, 'lectura-2')
  assert.equal(json.metricas.http_req_duration['p(95)'], 700)
  assert.equal(json.cumpleTodosLosUmbrales, false)
})

test('el HTML es sencillo, no importa nada de internet y escapa lo que recibe', () => {
  const salida = construirResumen(datos(), { titulo: '<b>Hola</b> & "chau"', carpeta: '', nombre: 'x', etapas: ETAPAS, limites: LIMITES })
  const html = salida['x.html']
  assert.match(html, /^<!DOCTYPE html>/)
  assert.ok(!/https?:\/\//i.test(html), 'no debe tener direcciones externas')
  assert.ok(!/<script|<link|<img|@import|src=/i.test(html), 'no debe cargar scripts, hojas ni imágenes')
  assert.ok(html.includes('&lt;b&gt;Hola&lt;/b&gt; &amp; &quot;chau&quot;'))
  assert.ok(html.includes('p(95)&lt;800'), 'los umbrales se muestran con su expresión escapada')
})

test('el HTML muestra los umbrales con su valor medido y el punto de quiebre', () => {
  const html = construirResumen(datos(), { titulo: 'Estrés', carpeta: '', nombre: 'x', etapas: ETAPAS, limites: LIMITES })['x.html']
  assert.ok(html.includes('lectura-2'))
  assert.ok(html.includes('Punto de quiebre'))
  assert.ok(html.includes('No cumple'))
  assert.ok(html.includes('700'))
})

test('nada del setup (la sesión) llega al JSON ni al HTML', () => {
  const salida = construirResumen(datos(), { titulo: 'X', carpeta: '', nombre: 'x', etapas: ETAPAS, limites: LIMITES })
  for (const texto of Object.values(salida)) {
    assert.ok(!texto.includes('SECRETO-DE-SESION'))
  }
})

test('las notas del script se muestran en el HTML y en el JSON', () => {
  const salida = construirResumen(datos(), { titulo: 'X', carpeta: '', nombre: 'x', etapas: [], limites: LIMITES, notas: ['Cloudflare bloqueó 3 solicitudes'] })
  assert.ok(salida['x.html'].includes('Cloudflare bloqueó 3 solicitudes'))
  assert.deepEqual(JSON.parse(salida['x.json']).notas, ['Cloudflare bloqueó 3 solicitudes'])
})

test('una etapa puede traer sus propios límites, más holgados que los generales', () => {
  const holgados = { p95: 1000, p99: 1500, errores: 0.01 }
  const filas = evaluarEtapas(datos(), [{ id: 'lectura-2', usuarios: 15, limites: holgados }], LIMITES)
  assert.equal(filas[0].cumple, true, 'p95 950 cumple el límite propio de 1000 aunque no el general de 800')
})

test('puntosDeQuiebre da el primer fallo de cada grupo de etapas, o ninguno', () => {
  const filas = [
    { id: 'lectura-1', usuarios: 5, cumple: true },
    { id: 'lectura-2', usuarios: 15, cumple: false },
    { id: 'lectura-3', usuarios: 30, cumple: false },
    { id: 'escritura-1', usuarios: 2, cumple: true },
    { id: 'escritura-2', usuarios: 4, cumple: true },
  ]
  assert.deepEqual(puntosDeQuiebre(filas), [
    { grupo: 'lectura', id: 'lectura-2', usuarios: 15 },
    { grupo: 'escritura', id: null, usuarios: null },
  ])
})

test('el informe lista el punto de quiebre de cada grupo', () => {
  const etapas = [...ETAPAS, { id: 'escritura-1', usuarios: 2, limites: LIMITES }]
  const salida = construirResumen(datos(), { titulo: 'X', carpeta: '', nombre: 'x', etapas, limites: LIMITES })
  const json = JSON.parse(salida['x.json'])
  assert.deepEqual(json.puntosDeQuiebre.map((p) => [p.grupo, p.id]), [['lectura', 'lectura-2'], ['escritura', null]])
  assert.ok(salida['x.html'].includes('escritura'))
})

test('sin métricas no falla', () => {
  const salida = construirResumen({ metrics: {}, state: {} }, { titulo: 'Vacío', carpeta: '', nombre: 'v', etapas: [], limites: LIMITES })
  assert.ok(salida['v.html'].includes('Vacío'))
})
