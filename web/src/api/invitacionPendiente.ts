/*
 * Invitación pendiente de una cuenta existente (T160, P076, FR-048, RNF-12). La persona que ya tiene cuenta abre el enlace de su
 * invitación sin sesión, inicia sesión y debe volver sola a la activación sin abrir el enlace otra vez. Para eso, y solo para ese
 * caso, el token se guarda de forma temporal en `sessionStorage` (nunca en `localStorage`, ni en la dirección, ni en una consulta
 * o una cookie): una sola clave, con vencimiento a los 30 minutos, que se borra al activar el perfil, al invalidarse la
 * invitación y al vencer. `sessionStorage` desaparece al cerrar la pestaña. Las invitaciones de cuentas nuevas y de
 * superadministradores nunca se guardan.
 */

const CLAVE = 'mpv.invitacion.pendiente'

/** Vigencia del token guardado: 30 minutos desde que se guardó por primera vez. */
export const VIGENCIA_DE_LA_INVITACION_PENDIENTE_MS = 30 * 60 * 1000

/** Longitud máxima de un token de la API (la misma que acepta la lectura del fragmento). */
const LONGITUD_MAXIMA = 1024

/** Lo mínimo de `Storage` que usa el módulo; las pruebas pasan un doble. */
export type AlmacenTemporal = Pick<Storage, 'getItem' | 'setItem' | 'removeItem'>

/** `sessionStorage` puede no existir o lanzar (modo privado, datos bloqueados): en ese caso no se guarda nada. */
function almacenDelNavegador(): AlmacenTemporal | null {
  try {
    return window.sessionStorage
  } catch {
    return null
  }
}

/** Lee y valida el valor guardado; un valor dañado o vencido se borra y devuelve `null`. */
function leerGuardado(ahora: number, almacen: AlmacenTemporal): { token: string; vence: number } | null {
  try {
    const crudo = almacen.getItem(CLAVE)
    if (crudo === null) {
      return null
    }
    const valor: unknown = JSON.parse(crudo)
    if (
      typeof valor === 'object' &&
      valor !== null &&
      'token' in valor &&
      'vence' in valor &&
      typeof valor.token === 'string' &&
      typeof valor.vence === 'number' &&
      valor.token !== '' &&
      valor.vence > ahora
    ) {
      return { token: valor.token, vence: valor.vence }
    }
    almacen.removeItem(CLAVE)
  } catch {
    borrarInvitacionPendiente(almacen)
  }
  return null
}

/** Guarda el token. El mismo token otra vez no extiende su vigencia; uno distinto reemplaza al guardado. */
export function guardarInvitacionPendiente(
  token: string,
  ahora: number = Date.now(),
  almacen: AlmacenTemporal | null = almacenDelNavegador(),
): void {
  if (almacen === null || token === '' || token.length > LONGITUD_MAXIMA) {
    return
  }
  try {
    const actual = leerGuardado(ahora, almacen)
    if (actual?.token === token) {
      return
    }
    almacen.setItem(CLAVE, JSON.stringify({ token, vence: ahora + VIGENCIA_DE_LA_INVITACION_PENDIENTE_MS }))
  } catch {
    // Sin almacenamiento la persona tendrá que abrir el enlace otra vez después de iniciar sesión.
  }
}

/** Devuelve el token guardado si no venció; si venció o está dañado, lo borra y devuelve `null`. */
export function leerInvitacionPendiente(ahora: number = Date.now(), almacen: AlmacenTemporal | null = almacenDelNavegador()): string | null {
  return almacen === null ? null : (leerGuardado(ahora, almacen)?.token ?? null)
}

/** Borra el token guardado (al activar el perfil o al invalidarse la invitación). */
export function borrarInvitacionPendiente(almacen: AlmacenTemporal | null = almacenDelNavegador()): void {
  try {
    almacen?.removeItem(CLAVE)
  } catch {
    // Sin almacenamiento no hay nada que borrar.
  }
}
