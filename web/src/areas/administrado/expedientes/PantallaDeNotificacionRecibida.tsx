/*
 * Notificación recibida (pantalla 47, T446 y T447, bloque B de la enmienda 23). Esqueleto de T446: la pantalla llega con T447.
 */
import { clienteDeApi } from '../../../api/cliente'

export interface PropiedadesDeLaNotificacionRecibida {
  cliente?: typeof clienteDeApi
  notificacionId: string
}

export function PantallaDeNotificacionRecibida(_propiedades: PropiedadesDeLaNotificacionRecibida) {
  return null
}
