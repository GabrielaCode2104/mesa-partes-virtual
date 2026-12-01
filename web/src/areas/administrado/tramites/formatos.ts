/*
 * Formatos de los trámites (T232, FR-205): costo en soles y plazo en días hábiles, tal como los lee la persona. El servidor
 * entrega el costo como texto con dos decimales («15.00»); la interfaz nunca lo convierte a número para no perder exactitud.
 */

/** Costo para mostrar: «S/ 15.00» o «Gratuito» cuando es cero. */
export function formatearCosto(costo: string): string {
  return /^0+(\.0+)?$/.test(costo) ? 'Gratuito' : `S/ ${costo}`
}

/** Plazo para mostrar: «1 día hábil» o «3 días hábiles». */
export function formatearPlazo(dias: number): string {
  return dias === 1 ? '1 día hábil' : `${dias} días hábiles`
}

/** Texto de la condición de un requisito; vacío si se pide siempre. */
export function textoDeLaCondicion(condicion: string): string {
  return condicion === 'representante_no_padre_madre' ? 'Solo si presenta un apoderado' : ''
}
