/*
 * Logotipo de la institución (T086, FR-001, FR-003, FR-006). Solo PNG, JPEG o WebP de hasta 1 MB; no se aceptan SVG
 * (P024). La interfaz valida antes de enviar para ahorrar una solicitud; la API vuelve a validar por la firma de bytes.
 */
import type { clienteDeApi } from '../../../api/cliente'
import { resolver } from '../../../api/cliente'

export const TIPOS_DE_LOGOTIPO = ['image/png', 'image/jpeg', 'image/webp'] as const
export const MAXIMO_DE_BYTES_DEL_LOGOTIPO = 1_048_576

/** Mensaje de error del archivo, o `undefined` si es aceptable. */
export function errorDelLogotipo(archivo: File): string | undefined {
  if (!(TIPOS_DE_LOGOTIPO as readonly string[]).includes(archivo.type)) {
    return 'El logotipo debe ser una imagen PNG, JPEG o WebP.'
  }
  if (archivo.size > MAXIMO_DE_BYTES_DEL_LOGOTIPO) {
    return 'El logotipo supera el tamaño permitido de 1 MB.'
  }
  return undefined
}

/** Sube o reemplaza el logotipo de una institución como cuerpo `multipart/form-data`. */
export function subirLogotipo(cliente: typeof clienteDeApi, institucionId: string, archivo: File) {
  return resolver(
    cliente.PUT('/plataforma/instituciones/{institucionId}/logotipo', {
      params: { path: { institucionId } },
      body: { archivo: '' },
      // El contrato describe el archivo como binario; el cuerpo real se arma con FormData.
      bodySerializer: () => {
        const formulario = new FormData()
        formulario.append('archivo', archivo)
        return formulario
      },
    }),
  )
}
