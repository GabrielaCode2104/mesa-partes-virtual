/*
 * Aviso que sigue a una acción del personal (T292): al derivar o observar un expediente la persona vuelve a su bandeja y allí
 * lee el resultado. El texto viaja en el estado de la navegación y la bandeja lo limpia del historial para que no reaparezca al
 * recargar, como en la lista de trámites.
 */

/** Estado de navegación que lleva el aviso a la bandeja. */
export interface EstadoConAvisoDeGestion {
  avisoDeGestion: string
}

/** El aviso del estado de navegación, o `null` si no trae uno. */
export function leerAvisoDeGestion(estado: unknown): string | null {
  if (typeof estado === 'object' && estado !== null && 'avisoDeGestion' in estado && typeof estado.avisoDeGestion === 'string') {
    return estado.avisoDeGestion
  }
  return null
}
