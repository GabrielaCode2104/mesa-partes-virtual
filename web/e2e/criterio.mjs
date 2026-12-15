/*
 * Criterio de aprobación de las pruebas de extremo a extremo (T300, FR-330, R-236). Función pura sobre el informe JSON de
 * Playwright, sin paquetes. El resultado solo lleva identificadores y estados: el informe completo puede citar lo que la prueba
 * escribió en un campo, y por eso nunca se copia un mensaje de error.
 */

/** Los escenarios automatizados de R-236. Los manuales (E2E-14 a E2E-16) no entran en el porcentaje. */
export const ESCENARIOS_AUTOMATIZADOS = [
  { id: 'E2E-01', critico: true },
  { id: 'E2E-02', critico: true },
  { id: 'E2E-03', critico: true },
  { id: 'E2E-04', critico: true },
  { id: 'E2E-05', critico: true },
  { id: 'E2E-06', critico: false },
  { id: 'E2E-07', critico: false },
  { id: 'E2E-08', critico: false },
  { id: 'E2E-09', critico: false },
  { id: 'E2E-10', critico: false },
  { id: 'E2E-11', critico: false },
  { id: 'E2E-12', critico: false },
  { id: 'E2E-13', critico: false },
]

/** Porcentaje mínimo de escenarios automatizados que deben pasar. */
export const PORCENTAJE_MINIMO = 90

/** Recorre las suites anidadas del informe y devuelve el estado de cada prueba por su identificador E2E-nn. */
function estadosPorId(informe) {
  const estados = new Map()
  const recorrer = (suite) => {
    for (const especificacion of suite.specs ?? []) {
      const id = /^(E2E-\d+)/.exec(especificacion.title)?.[1]
      if (id === undefined) {
        continue
      }
      estados.set(id, especificacion.tests?.[0]?.status)
    }
    for (const hija of suite.suites ?? []) {
      recorrer(hija)
    }
  }
  for (const suite of informe.suites ?? []) {
    recorrer(suite)
  }
  return estados
}

/** Traduce el estado de Playwright a uno de los cuatro que usa el informe. */
function estadoDe(estadoDePlaywright) {
  switch (estadoDePlaywright) {
    case 'expected':
    case 'flaky':
      return 'aprobado'
    case 'skipped':
      return 'omitido'
    case undefined:
      return 'no ejecutado'
    default:
      return 'fallido'
  }
}

/** Aplica el criterio: al menos 90 % de los automatizados aprobados y todos los críticos aprobados. */
export function evaluar(informe) {
  const estados = estadosPorId(informe)
  const escenarios = ESCENARIOS_AUTOMATIZADOS.map((escenario) => ({
    id: escenario.id,
    critico: escenario.critico,
    estado: estadoDe(estados.get(escenario.id)),
  }))
  const aprobados = escenarios.filter((escenario) => escenario.estado === 'aprobado').length
  const porcentaje = Math.round((aprobados / escenarios.length) * 1000) / 10
  const criticosAprobados = escenarios.filter((escenario) => escenario.critico).every((escenario) => escenario.estado === 'aprobado')
  return {
    escenarios,
    total: escenarios.length,
    aprobados,
    porcentaje,
    porcentajeMinimo: PORCENTAJE_MINIMO,
    criticosAprobados,
    cumple: porcentaje >= PORCENTAJE_MINIMO && criticosAprobados,
  }
}
