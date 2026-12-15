/*
 * Evalúa el criterio de aprobación de las pruebas de extremo a extremo (T300, FR-330). Lee `test-results/resultados.json`, que deja
 * `npm run e2e`, imprime cada escenario con su estado y guarda la evidencia sin mensajes de error en
 * `../docs/evidencias/e2e/criterio.json`. Termina con código 1 si el criterio no se cumple.
 */
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { evaluar } from './criterio.mjs'

const entrada = fileURLToPath(new URL('../test-results/resultados.json', import.meta.url))
const carpetaDeSalida = fileURLToPath(new URL('../../docs/evidencias/e2e/', import.meta.url))

let informe
try {
  informe = JSON.parse(readFileSync(entrada, 'utf8'))
} catch {
  console.error('No hay informe. Corra primero «npm run e2e» desde web/.')
  process.exit(2)
}

const resultado = evaluar(informe)
for (const escenario of resultado.escenarios) {
  console.log(`${escenario.id}  ${escenario.critico ? 'crítico' : 'normal '}  ${escenario.estado}`)
}
console.log(`\nAprobados ${resultado.aprobados} de ${resultado.total} (${resultado.porcentaje} %, mínimo ${resultado.porcentajeMinimo} %).`)
console.log(`Críticos aprobados: ${resultado.criticosAprobados ? 'sí' : 'no'}.`)
console.log(resultado.cumple ? 'El criterio SE CUMPLE.' : 'El criterio NO se cumple.')

mkdirSync(carpetaDeSalida, { recursive: true })
writeFileSync(`${carpetaDeSalida}criterio.json`, `${JSON.stringify({ generadoEn: new Date().toISOString(), ...resultado }, null, 2)}\n`)
process.exit(resultado.cumple ? 0 : 1)
