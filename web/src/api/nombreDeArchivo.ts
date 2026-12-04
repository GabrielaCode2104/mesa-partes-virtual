/*
 * Nombres de archivo largos (T375, RNF-29 d, observación 13): se acortan en el medio con puntos suspensivos y conservan la extensión
 * (`partida-de-naci….pdf`). El nombre completo sigue disponible para lectores de pantalla y al pasar el puntero (`NombreDeArchivo`).
 */

/** Largo máximo del nombre que se ve, con los puntos suspensivos y la extensión incluidos. */
export const LARGO_MAXIMO_DEL_NOMBRE = 20

const PUNTOS_SUSPENSIVOS = '…'

/** La extensión (`.pdf`) si el nombre tiene un nombre antes de ella; un nombre que empieza con punto no la tiene. */
const EXTENSION = /(?<=.)\.[A-Za-z0-9]{1,5}$/u

/** El nombre con a lo más `maximo` caracteres: si no cabe, se recorta antes de la extensión y se agregan puntos suspensivos. */
export function acortarNombreDeArchivo(nombre: string, maximo: number = LARGO_MAXIMO_DEL_NOMBRE): string {
  const letras = Array.from(nombre) // por caracteres y no por unidades UTF-16, para no partir una letra
  if (letras.length <= maximo) {
    return nombre
  }
  const extension = EXTENSION.exec(nombre)?.[0] ?? ''
  const largoDeLaExtension = Array.from(extension).length
  const largoDelInicio = maximo - largoDeLaExtension - PUNTOS_SUSPENSIVOS.length
  if (largoDelInicio < 1) {
    // La extensión no deja lugar para el inicio del nombre: se acorta todo al final.
    return `${letras.slice(0, maximo - PUNTOS_SUSPENSIVOS.length).join('')}${PUNTOS_SUSPENSIVOS}`
  }
  return `${letras.slice(0, largoDelInicio).join('')}${PUNTOS_SUSPENSIVOS}${extension}`
}
