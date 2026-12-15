/*
 * Prueba del evaluador del criterio de aprobación de extremo a extremo (T300, FR-330). Se corre con
 * `node --test e2e/criterio.prueba.mjs` (el nombre evita que Playwright la tome como una de sus pruebas).
 */
import assert from 'node:assert/strict'
import { test } from 'node:test'
import { ESCENARIOS_AUTOMATIZADOS, evaluar } from './criterio.mjs'

/** Un informe JSON de Playwright reducido: una prueba por escenario con el estado dado (por defecto todas pasan). */
function informe(estados = {}) {
  const specs = ESCENARIOS_AUTOMATIZADOS.map((escenario) => ({
    title: `${escenario.id} un escenario`,
    tests: [{ status: estados[escenario.id] ?? 'expected', results: [{ status: 'passed', error: { message: 'no debe copiarse al resultado' } }] }],
  }))
  // Los escenarios llegan repartidos en suites anidadas, como en el informe real.
  return { suites: [{ title: 'a.spec.ts', specs: specs.slice(0, 6), suites: [{ title: 'grupo', specs: specs.slice(6), suites: [] }] }] }
}

test('hay 13 escenarios automatizados y cinco críticos', () => {
  assert.equal(ESCENARIOS_AUTOMATIZADOS.length, 13)
  assert.deepEqual(
    ESCENARIOS_AUTOMATIZADOS.filter((e) => e.critico).map((e) => e.id),
    ['E2E-01', 'E2E-02', 'E2E-03', 'E2E-04', 'E2E-05'],
  )
})

test('cumple cuando pasan todos', () => {
  const resultado = evaluar(informe())
  assert.equal(resultado.cumple, true)
  assert.equal(resultado.aprobados, 13)
  assert.equal(resultado.porcentaje, 100)
})

test('cumple con 12 de 13 si fallan solo uno normal', () => {
  const resultado = evaluar(informe({ 'E2E-09': 'unexpected' }))
  assert.equal(resultado.aprobados, 12)
  assert.equal(resultado.cumple, true)
})

test('no cumple con 11 de 13 aunque los críticos pasen', () => {
  const resultado = evaluar(informe({ 'E2E-09': 'unexpected', 'E2E-10': 'unexpected' }))
  assert.equal(resultado.aprobados, 11)
  assert.equal(resultado.cumple, false)
})

test('no cumple si falla un crítico aunque pase más del 90 %', () => {
  const resultado = evaluar(informe({ 'E2E-05': 'unexpected' }))
  assert.equal(resultado.aprobados, 12)
  assert.equal(resultado.criticosAprobados, false)
  assert.equal(resultado.cumple, false)
})

test('una omisión no cuenta como aprobada', () => {
  const resultado = evaluar(informe({ 'E2E-02': 'skipped' }))
  assert.equal(resultado.escenarios.find((e) => e.id === 'E2E-02').estado, 'omitido')
  assert.equal(resultado.cumple, false)
})

test('un escenario ausente del informe cuenta como no ejecutado', () => {
  const reducido = { suites: [{ title: 'a', specs: [], suites: [] }] }
  const resultado = evaluar(reducido)
  assert.equal(resultado.aprobados, 0)
  assert.ok(resultado.escenarios.every((e) => e.estado === 'no ejecutado'))
  assert.equal(resultado.cumple, false)
})

test('el resultado solo lleva identificadores y estados, nunca mensajes de error', () => {
  const texto = JSON.stringify(evaluar(informe({ 'E2E-09': 'unexpected' })))
  assert.ok(!texto.includes('no debe copiarse'))
})
