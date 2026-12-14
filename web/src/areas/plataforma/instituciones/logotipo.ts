/*
 * Logotipo de la institución (T086, FR-001, FR-003, FR-006; T468, enmienda 28). Solo PNG, JPEG o WebP; no se aceptan SVG
 * (P024). La interfaz comprueba el tipo antes de ajustar la imagen (`ajusteDeLogotipo.ts`, que la deja de 512 × 512 px y de
 * menos de 1 MB, de modo que ya no se exige un tamaño al archivo original); la API vuelve a validar por la firma de bytes.
 */
import type { clienteDeApi } from '../../../api/cliente'
import { resolver } from '../../../api/cliente'

export const TIPOS_DE_LOGOTIPO = ['image/png', 'image/jpeg', 'image/webp'] as const

/** Mensaje de error del tipo del archivo, o `undefined` si es aceptable. */
export function errorDelLogotipo(archivo: File): string | undefined {
  if (!(TIPOS_DE_LOGOTIPO as readonly string[]).includes(archivo.type)) {
    return 'El logotipo debe ser una imagen PNG, JPEG o WebP.'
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
