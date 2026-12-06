/*
 * Destino tras una sesión (T073, FR-018 a FR-022). El estado de la sesión que informa la API decide el paso siguiente:
 * verificar el segundo factor, configurarlo (obligatorio para el personal) o entrar a la pantalla del rol.
 */
import { RUTAS } from '../rutas/areas'
import type { components } from './esquema'
import { leerInvitacionPendiente } from './invitacionPendiente'

export type SesionActual = components['schemas']['SesionActual']

/** Roles del personal de gestión: su pantalla de inicio es su bandeja (T291, módulo 2). */
const ROLES_DE_GESTION: ReadonlySet<string> = new Set(['mesa_partes', 'responsable_area', 'director'])

/** Ruta a la que debe ir la persona según el estado y los roles de su sesión. */
export function destinoTrasSesion(sesion: SesionActual): string {
  if (sesion.estado === 'pendiente_segundo_factor') {
    return RUTAS.administrado.verificacion
  }
  if (sesion.estado === 'pendiente_configurar_segundo_factor') {
    return RUTAS.administrado.configurarSegundoFactor
  }
  // T160: quien dejó una invitación para su cuenta existente vuelve sola a activarla, sin abrir el enlace otra vez.
  if (leerInvitacionPendiente() !== null) {
    return RUTAS.administrado.invitacion
  }
  if (sesion.roles.includes('superadministrador')) {
    return RUTAS.plataforma.inicio
  }
  // T169 y T291: solo el administrador de la institución entra al panel de administración; el resto del personal, a su bandeja.
  if (sesion.roles.includes('administrador_institucion')) {
    return RUTAS.institucion.inicio
  }
  if (sesion.roles.some((rol) => ROLES_DE_GESTION.has(rol))) {
    return RUTAS.institucion.bandeja
  }
  return RUTAS.administrado.casilla
}
