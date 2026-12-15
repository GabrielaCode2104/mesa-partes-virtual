/*
 * Pruebas de las etapas de la prueba de estrés (T519). Se corren con `node --test "tools/carga/lib/*.prueba.js"` (sin k6).
 */
import assert from 'node:assert/strict'
import { test } from 'node:test'
import { construirEtapas, etapaEn, escalonesDeK6 } from './etapas.js'

test('seis etapas crecientes que terminan en el máximo', () => {
  const etapas = construirEtapas({ maximo: 60, segundosPorEtapa: 40, prefijo: 'lectura' })
  assert.equal(etapas.length, 6)
  assert.deepEqual(etapas.map((e) => e.id), ['lectura-1', 'lectura-2', 'lectura-3', 'lectura-4', 'lectura-5', 'lectura-6'])
  assert.equal(etapas.at(-1).usuarios, 60)
  const usuarios = etapas.map((e) => e.usuarios)
  assert.deepEqual([...usuarios].sort((a, b) => a - b), usuarios, 'deben ir de menor a mayor')
  assert.ok(new Set(usuarios).size === usuarios.length, 'sin repetir')
})

test('un máximo pequeño no repite usuarios ni baja de uno', () => {
  const etapas = construirEtapas({ maximo: 6, segundosPorEtapa: 20, prefijo: 'e' })
  const usuarios = etapas.map((e) => e.usuarios)
  assert.ok(usuarios.every((u) => u >= 1))
  assert.deepEqual([...usuarios].sort((a, b) => a - b), usuarios)
})

test('cada etapa ocupa su ventana de tiempo, una tras otra', () => {
  const etapas = construirEtapas({ maximo: 60, segundosPorEtapa: 40, prefijo: 'x' })
  assert.deepEqual([etapas[0].desdeSegundos, etapas[0].hastaSegundos], [0, 40])
  assert.deepEqual([etapas[1].desdeSegundos, etapas[1].hastaSegundos], [40, 80])
  assert.equal(etapas.at(-1).hastaSegundos, 240)
})

test('etapaEn devuelve la etapa que corresponde al tiempo transcurrido', () => {
  const etapas = construirEtapas({ maximo: 60, segundosPorEtapa: 40, prefijo: 'x' })
  assert.equal(etapaEn(0, etapas), 'x-1')
  assert.equal(etapaEn(39_999, etapas), 'x-1')
  assert.equal(etapaEn(40_000, etapas), 'x-2')
  assert.equal(etapaEn(239_999, etapas), 'x-6')
  assert.equal(etapaEn(500_000, etapas), 'x-6', 'pasado el final se queda en la última')
})

test('escalonesDeK6 sube en 5 segundos y se sostiene el resto, y baja a cero al final', () => {
  const etapas = construirEtapas({ maximo: 10, segundosPorEtapa: 20, prefijo: 'x' })
  const escalones = escalonesDeK6(etapas, 10)
  assert.deepEqual(escalones.slice(0, 2), [
    { duration: '5s', target: etapas[0].usuarios },
    { duration: '15s', target: etapas[0].usuarios },
  ])
  assert.deepEqual(escalones.at(-1), { duration: '10s', target: 0 })
  const total = escalones.reduce((suma, e) => suma + Number.parseInt(e.duration, 10), 0)
  assert.equal(total, etapas.at(-1).hastaSegundos + 10)
})
