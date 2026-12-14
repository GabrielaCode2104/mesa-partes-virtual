/*
 * Nombres que no pueden ser el subdominio de una institución (T476, FR-002, R-232). Es una copia de
 * `Subdominio.NombresReservados` del servidor, en el mismo orden; la prueba de arquitectura `ReglasCopiadasEnLaWebTests` exige
 * la misma lista. La ayuda del campo se arma con ella, de modo que agregar un nombre aquí lo agrega al texto.
 */
export const NOMBRES_RESERVADOS = ['www', 'api', 'admin', 'app', 'mail', 'static', 'status', 'correo'] as const

/** «No se puede usar www, api, … ni correo.», con todos los nombres de la lista. */
export function textoDeNombresReservados(): string {
  const anteriores = NOMBRES_RESERVADOS.slice(0, -1).join(', ')
  const ultimo = NOMBRES_RESERVADOS[NOMBRES_RESERVADOS.length - 1]
  return `No se puede usar ${anteriores} ni ${ultimo}.`
}
