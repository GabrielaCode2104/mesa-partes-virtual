/*
 * Cifras de las reglas del servidor que la web repite para validar y explicar antes de llamar a la API (T476, R-232). Cada valor
 * copia una constante del servidor, indicada al lado; la prueba de arquitectura `ReglasCopiadasEnLaWebTests` lee este archivo y
 * exige los mismos valores, y además que ningún texto de la web escriba estas cifras a mano. Los textos se arman con ellas.
 */

/** `Subdominio.LongitudMinima`. */
export const SUBDOMINIO_LONGITUD_MINIMA = 3

/** `Subdominio.LongitudMaxima`. */
export const SUBDOMINIO_LONGITUD_MAXIMA = 30

/** `SeguridadOptions.LongitudMinimaDeContrasena`. */
export const CONTRASENA_LONGITUD_MINIMA = 12

/** `SeguridadOptions.LongitudMaximaDeContrasena`. */
export const CONTRASENA_LONGITUD_MAXIMA = 128

/** `SeguridadOptions.VigenciaDelCodigo`, en minutos. */
export const MINUTOS_DE_VIGENCIA_DEL_CODIGO = 10

/** `Logotipo.TamanoMaximo`. */
export const LOGOTIPO_BYTES_MAXIMOS = 1_048_576

/** `Logotipo.DimensionMaxima`, en píxeles por lado. */
export const LOGOTIPO_LADO_MAXIMO = 1024

/** `ReglasDeDocumentos.TamanoMaximoPorArchivo`. */
export const ADJUNTO_BYTES_MAXIMOS = 5_242_880

/** `ReglasDeDocumentos.ArchivosMaximosPorExpediente`. */
export const ADJUNTOS_MAXIMOS_POR_EXPEDIENTE = 10

/** `ReglasDeDocumentos.TamanoMaximoPorExpediente`. */
export const ADJUNTOS_BYTES_MAXIMOS_POR_EXPEDIENTE = 20_971_520

const BYTES_POR_MEGABYTE = 1_048_576

/** Megabytes enteros de una cifra en bytes («1» para 1 048 576). */
export function enMegabytes(bytes: number): number {
  return Math.round(bytes / BYTES_POR_MEGABYTE)
}

/** Mensajes de la contraseña que repiten las pantallas que la piden. */
export const MENSAJES_DE_CONTRASENA = {
  corta: `La contraseña debe tener al menos ${CONTRASENA_LONGITUD_MINIMA} caracteres.`,
  larga: `La contraseña puede tener hasta ${CONTRASENA_LONGITUD_MAXIMA} caracteres.`,
  rango: `De ${CONTRASENA_LONGITUD_MINIMA} a ${CONTRASENA_LONGITUD_MAXIMA} caracteres.`,
  minimo: `Al menos ${CONTRASENA_LONGITUD_MINIMA} caracteres.`,
} as const

/** Formatos y tamaño máximo de un adjunto, para la ayuda de adjuntar y de subsanar. */
export const TEXTO_DE_ARCHIVOS_ACEPTADOS = `Se aceptan archivos PDF, JPG o PNG de hasta ${enMegabytes(ADJUNTO_BYTES_MAXIMOS)} MB.`

/** Mensaje de un archivo que supera el tamaño máximo de un adjunto. */
export function textoDeArchivoDemasiadoGrande(nombre: string): string {
  return `«${nombre}» supera los ${enMegabytes(ADJUNTO_BYTES_MAXIMOS)} MB. Reduzca su tamaño (por ejemplo, escaneándolo en menor resolución) y vuelva a intentarlo.`
}

/** «Vence en 10 minutos.» con la vigencia del código del servidor. */
export const TEXTO_DE_VIGENCIA_DEL_CODIGO = `Vence en ${MINUTOS_DE_VIGENCIA_DEL_CODIGO} minutos.`
