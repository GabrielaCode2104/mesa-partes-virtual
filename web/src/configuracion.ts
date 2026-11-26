/*
 * Configuración de la interfaz que cambia según el entorno. El dominio base de la plataforma se toma de la variable de Vite
 * `VITE_DOMINIO_BASE` (por ejemplo `mpv.localhost` en desarrollo); si falta o no es un nombre de dominio válido, se usa el de
 * producción. Solo se admite un nombre de dominio, nunca una dirección completa, para no armar enlaces arbitrarios.
 */

/** Dominio de producción: las instituciones son `<subdominio>.mesadepartesvirtual.win` y la plataforma `admin.…`. */
export const DOMINIO_BASE_PREDETERMINADO = 'mesadepartesvirtual.win'

const NOMBRE_DE_DOMINIO = /^(?=.{4,253}$)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$/

/** Dominio base a partir del valor configurado; ignora uno ausente o que no sea un nombre de dominio. */
export function leerDominioBase(valor: unknown): string {
  if (typeof valor !== 'string') {
    return DOMINIO_BASE_PREDETERMINADO
  }
  const dominio = valor.trim().toLowerCase()
  return NOMBRE_DE_DOMINIO.test(dominio) ? dominio : DOMINIO_BASE_PREDETERMINADO
}

/** Dominio base de la plataforma en este entorno. */
export const DOMINIO_BASE = leerDominioBase(import.meta.env.VITE_DOMINIO_BASE)
