import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { mkdtempSync, readFileSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import { test } from 'node:test'
import { fileURLToPath } from 'node:url'

// Pruebas de las reglas de RNF-12 y FR-035 (sin paquetes nuevos: node --test y la CLI de Spectral).

const raiz = join(dirname(fileURLToPath(import.meta.url)), '..')
const cli = join(raiz, 'node_modules', '@stoplight', 'spectral-cli', 'dist', 'index.js')
const reglas = join(raiz, 'reglas.yaml')
const contratoReal = join(raiz, '..', '..', 'specs', '001-instituciones-auth-casilla', 'contracts', 'openapi.yaml')

/** Ejecuta Spectral sobre un contrato y devuelve la lista de resultados en JSON. */
function revisar(contrato) {
  // El JSON se escribe en un archivo temporal porque la salida estándar mezcla el JSON con un resumen.
  const carpeta = mkdtempSync(join(tmpdir(), 'spectral-'))
  const archivo = join(carpeta, 'resultado.json')
  try {
    const ejecucion = spawnSync(
      process.execPath,
      [cli, 'lint', contrato, '--ruleset', reglas, '--format', 'json', '--output', archivo],
      { encoding: 'utf8' },
    )
    // Con infracciones Spectral termina con código 1; cualquier otro código distinto de 0 es un fallo.
    assert.ok(ejecucion.status === 0 || ejecucion.status === 1, `Spectral falló: ${ejecucion.stderr}`)
    return JSON.parse(readFileSync(archivo, 'utf8'))
  } finally {
    rmSync(carpeta, { recursive: true, force: true })
  }
}

/** Cuenta los resultados de una regla por su código. */
function contar(resultados, codigo) {
  return resultados.filter((resultado) => resultado.code === codigo).length
}

test('correcto.yaml no tiene infracciones', () => {
  assert.deepEqual(revisar(join(raiz, 'pruebas', 'correcto.yaml')), [])
})

test('el contrato real no tiene infracciones', () => {
  assert.deepEqual(revisar(contratoReal), [])
})

test('infraccion.yaml falla con el número exacto de infracciones de cada regla', () => {
  const resultados = revisar(join(raiz, 'pruebas', 'infraccion.yaml'))

  // Rutas con {dni} y {correoElectronico}.
  assert.equal(contar(resultados, 'mpv-sin-datos-personales-en-rutas'), 2)
  // Parámetros dni, correoElectronico, token, celular, nombres (por $ref) y filtroNombre.
  assert.equal(contar(resultados, 'mpv-sin-datos-personales-en-parametros'), 6)
  // Parámetros buscar, q, terminoBusqueda y filtroNombre.
  assert.equal(contar(resultados, 'mpv-sin-busqueda-libre-en-consulta'), 4)
  assert.equal(resultados.length, 12)
})

// T203 (módulo 2): el linter revisa los dos contratos. El único parámetro de consulta con un nombre que podría
// parecer un dato es `data.id` del webhook de Mercado Pago, que es un identificador de pago y no un dato personal ni un
// token; las reglas no lo marcan, así que no hace falta ninguna excepción.
const contratoDelModuloDos = join(raiz, '..', '..', 'specs', '002-tramites-pagos-derivacion', 'contracts', 'openapi.yaml')

test('el contrato del módulo 2 no tiene infracciones', () => {
  assert.deepEqual(revisar(contratoDelModuloDos), [])
})

test('el script lint de package.json revisa los contratos de los dos módulos', () => {
  const paquete = JSON.parse(readFileSync(join(raiz, 'package.json'), 'utf8'))
  assert.match(paquete.scripts.lint, /001-instituciones-auth-casilla\/contracts\/openapi\.yaml/)
  assert.match(paquete.scripts.lint, /002-tramites-pagos-derivacion\/contracts\/openapi\.yaml/)
})

test('los filtros cerrados accion, pagina, desde, hasta y valor pasan', () => {
  const resultados = revisar(contratoReal)
  assert.equal(contar(resultados, 'mpv-sin-busqueda-libre-en-consulta'), 0)
  assert.equal(contar(resultados, 'mpv-sin-datos-personales-en-parametros'), 0)
})
