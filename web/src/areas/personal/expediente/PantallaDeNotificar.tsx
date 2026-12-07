/*
 * Notificar la respuesta (pantalla 59, T446 y T447, bloque B de la enmienda 23). Esqueleto de T446: la pantalla llega con T447.
 */
import { clienteDeApi } from '../../../api/cliente'

export interface PropiedadesDeNotificar {
  cliente?: typeof clienteDeApi
  expedienteId: string
}

export function PantallaDeNotificar(_propiedades: PropiedadesDeNotificar) {
  return null
}
