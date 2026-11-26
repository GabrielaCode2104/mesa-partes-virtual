/*
 * Áreas de la interfaz (T070, research.md R-01). El subdominio determina el acceso: `admin.` es la plataforma
 * (superadministradores) y cualquier otro es una institución, donde conviven el área del administrado (celular) y la del
 * personal de la institución (escritorio, bajo /institucion).
 */

/** Acceso de la interfaz: la plataforma o una institución. */
export type Acceso = 'plataforma' | 'institucion'

/** Primer segmento del anfitrión de la plataforma (`admin.mesadepartesvirtual.win`). */
export const SUBDOMINIO_DE_PLATAFORMA = 'admin'

/** Determina el acceso a partir del anfitrión del navegador. Solo mira el primer segmento. */
export function accesoDelAnfitrion(anfitrion: string): Acceso {
  const primerSegmento = anfitrion.trim().toLowerCase().split('.')[0]
  return primerSegmento === SUBDOMINIO_DE_PLATAFORMA ? 'plataforma' : 'institucion'
}

/** Rutas de cada área. Las pantallas de cada ruta llegan en las tareas de las historias de usuario. */
export const RUTAS = {
  administrado: {
    portada: '/',
    ingresar: '/ingresar',
    verificacion: '/ingresar/verificacion',
    configurarSegundoFactor: '/seguridad/segundo-factor',
    registro: '/registro',
    olvideContrasena: '/olvide-contrasena',
    invitacion: '/invitacion',
    casilla: '/casilla',
    cuenta: '/cuenta',
  },
  institucion: {
    inicio: '/institucion',
  },
  plataforma: {
    inicio: '/plataforma',
    nuevaInstitucion: '/plataforma/instituciones/nueva',
  },
} as const
