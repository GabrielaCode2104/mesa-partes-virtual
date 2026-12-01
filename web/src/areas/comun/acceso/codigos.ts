/*
 * Códigos de recuperación (T073). Son 10 códigos base32 de 16 caracteres que la API entrega sin separadores; la
 * interfaz los muestra en 4 grupos de 4 separados por guiones para que se lean y se copien sin errores.
 */

/** Muestra un código de 16 caracteres en grupos de 4 separados por guiones (`K7QM-2XPA-H5TD-3WVN`). */
export function agruparCodigo(codigo: string): string {
  const limpio = codigo.replaceAll('-', '').replaceAll(' ', '').toUpperCase()
  if (limpio.length !== 16) {
    return codigo
  }
  return limpio.match(/.{4}/g)?.join('-') ?? codigo
}

/** Normaliza lo que escribe la persona: sin espacios ni guiones y en mayúsculas, como lo espera la API. */
export function normalizarCodigoDeRecuperacion(texto: string): string {
  return texto.replaceAll('-', '').replaceAll(' ', '').toUpperCase()
}

/** Quita los espacios del código de 6 dígitos de la aplicación autenticadora (`731 204` pasa a `731204`). */
export function normalizarCodigoDeAplicacion(texto: string): string {
  return texto.replaceAll(' ', '')
}

/** Copia texto al portapapeles; devuelve `false` si el navegador no lo permite (se pide copiarlo a mano). */
export async function copiarAlPortapapeles(texto: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(texto)
    return true
  } catch {
    return false
  }
}
