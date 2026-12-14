/*
 * Texto de los avisos (T379, FR-287, observación 20): los textos para el administrado mencionan el SMS solo si el despliegue activa
 * los avisos por SMS (`avisosPorSms` de `GET /institucion/actual`). Desde la enmienda 30, `avisosPorSms` refleja el canal SMS
 * (`Mensajeria:CanalSms`, apagado por defecto) y ya no hay códigos de verificación por SMS.
 */

/** «por correo y SMS» con los avisos por SMS activos y «por correo» sin ellos. */
export function porCorreoYSms(avisosPorSms: boolean): string {
  return avisosPorSms ? 'por correo y SMS' : 'por correo'
}
