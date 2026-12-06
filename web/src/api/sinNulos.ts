/*
 * Los contratos de la API no declaran campos anulables (T396, enmienda 18): un dato ausente viene ausente. Como defensa, la web
 * trata un `null` que llegue como un campo ausente, así una respuesta con `resumen: null` o `observacion: null` no rompe la
 * pantalla con «Cannot read properties of null».
 */

/** Copia del valor sin las propiedades en `null`, a cualquier nivel. Los elementos de una lista se conservan. */
export function sinNulos<T>(valor: T): T {
  if (Array.isArray(valor)) {
    return valor.map((elemento: unknown) => sinNulos(elemento)) as T
  }
  if (typeof valor === 'object' && valor !== null) {
    const copia: Record<string, unknown> = {}
    for (const [clave, contenido] of Object.entries(valor)) {
      if (contenido !== null) {
        copia[clave] = sinNulos(contenido)
      }
    }
    return copia as T
  }
  return valor
}
