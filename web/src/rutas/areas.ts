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
    /** Destino del enlace del correo de recuperación (`IConstructorDeEnlaces.EnlaceDeRestablecimiento`); el token va en el fragmento. */
    restablecerContrasena: '/restablecer-contrasena',
    invitacion: '/invitacion',
    casilla: '/casilla',
    cuenta: '/cuenta',
    /** Pantalla 32 (T157): desactivar el segundo factor desde Mi cuenta (solo administrados). */
    desactivarSegundoFactor: '/cuenta/desactivar-segundo-factor',
    /** Pantalla 37 (T232): catálogo público de trámites, sin sesión. */
    tramites: '/tramites',
    /** Pantallas 42 y 43 (T274): dirección de retorno de Mercado Pago (`IEnlacesDePago`), con `?expediente=`. */
    retornoDelPago: '/pago/retorno',
  },
  institucion: {
    /** Pantallas 7 y 25 (T126): personal de la institución, la sección con que abre el panel de administración. */
    inicio: '/institucion',
    /** Pantallas 52 a 54 (T291): bandeja de mesa de partes, del responsable de área y de dirección. Reemplaza a la bienvenida. */
    bandeja: '/institucion/bandeja',
    /** Pantallas 55 a 57 (T292): los expedientes del personal cuelgan de esta ruta (`/:id`, `/:id/verificar` y `/:id/observar`). */
    expedientes: '/institucion/expedientes',
    /** Pantalla 23. */
    areas: '/institucion/areas',
    /** Pantalla 24. */
    invitarPersonal: '/institucion/personal/invitar',
    /** Pantalla 26. */
    horario: '/institucion/horario',
    /** Pantalla 27. */
    diasInhabiles: '/institucion/dias-inhabiles',
    /** Pantalla 28. */
    auditoria: '/institucion/auditoria',
    /** Pantalla 29. */
    administrados: '/institucion/administrados',
    /** Pantalla 49 (T233): lista de trámites de la administración. */
    tramites: '/institucion/tramites',
    /** Pantalla 50 (T233): formulario para crear un trámite. */
    tramiteNuevo: '/institucion/tramites/nuevo',
    /** Pantalla 51 (T274): pagos en línea (credenciales de Mercado Pago). */
    pagos: '/institucion/pagos',
  },
  plataforma: {
    inicio: '/plataforma',
    nuevaInstitucion: '/plataforma/instituciones/nueva',
    /** «Mi cuenta» del superadministrador (T512, FR-324). */
    cuenta: '/plataforma/cuenta',
  },
} as const

/** Ruta del detalle público de un trámite (pantalla 38, T232). */
export function rutaDelTramite(tramiteId: string): string {
  return `${RUTAS.administrado.tramites}/${tramiteId}`
}

/** Paso 2 de 4 de la presentación, «¿Para quién es el trámite?» (pantalla 60, T255). */
export function rutaDePresentacion(tramiteId: string): string {
  return `${RUTAS.administrado.tramites}/${tramiteId}/presentar`
}

/** Paso 3 de 4: adjuntar los documentos del borrador (pantalla 39, T255). */
export function rutaDeDocumentos(borradorId: string): string {
  return `/presentar/${borradorId}/documentos`
}

/** Paso 4 de 4: declarar y enviar (pantalla 40, T255). */
export function rutaDeEnvio(borradorId: string): string {
  return `/presentar/${borradorId}/enviar`
}

/** Seguimiento de un expediente del administrado (pantalla 45, T256). */
export function rutaDelExpediente(expedienteId: string): string {
  return `/expedientes/${expedienteId}`
}

/** Subsanar la observación de un expediente (pantalla 46, T293). */
export function rutaDeSubsanar(expedienteId: string): string {
  return `/expedientes/${expedienteId}/subsanar`
}

/** Pago de un expediente pendiente de pago (pantallas 41 y 42, T274). */
export function rutaDelPago(expedienteId: string): string {
  return `/expedientes/${expedienteId}/pagar`
}

/** Constancia imprimible (pantalla 48, T256). */
export function rutaDeLaConstancia(constanciaId: string): string {
  return `/constancias/${constanciaId}`
}

/** Expediente y hoja de ruta para el personal (pantalla 55, T292); la bandeja enlaza a cada expediente (T291). */
export function rutaDelExpedienteDeGestion(expedienteId: string): string {
  return `${RUTAS.institucion.expedientes}/${expedienteId}`
}

/** Verificar los requisitos y derivar (pantalla 57, T292). */
export function rutaDeVerificarYDerivar(expedienteId: string): string {
  return `${rutaDelExpedienteDeGestion(expedienteId)}/verificar`
}

/** Aprobar o denegar y firmar (pantalla 58, T305); la bandeja de dirección la abre con «Revisar y firmar». */
export function rutaDeResolver(expedienteId: string): string {
  return `${rutaDelExpedienteDeGestion(expedienteId)}/resolver`
}

/** Notificar la respuesta en la casilla (pantalla 59, T447); también muestra la notificación ya depositada. */
export function rutaDeNotificar(expedienteId: string): string {
  return `${rutaDelExpedienteDeGestion(expedienteId)}/notificar`
}

/** La respuesta notificada en la casilla del administrado (pantalla 47, T447); abrirla registra la lectura. */
export function rutaDeLaNotificacion(notificacionId: string): string {
  return `${RUTAS.administrado.casilla}/notificaciones/${notificacionId}`
}

/** Observar el expediente (pantalla 56, T292), con los requisitos no conformes ya marcados (`?requisito=clave`, FR-266). */
export function rutaDeObservar(expedienteId: string, requisitos: readonly string[] = []): string {
  const consulta = new URLSearchParams(requisitos.map((requisito) => ['requisito', requisito])).toString()
  return `${rutaDelExpedienteDeGestion(expedienteId)}/observar${consulta === '' ? '' : `?${consulta}`}`
}

/** Ruta del formulario de edición de un trámite en la administración (pantalla 50, T233). */
export function rutaDeEdicionDelTramite(tramiteId: string): string {
  return `${RUTAS.institucion.tramites}/${tramiteId}`
}

/**
 * Rutas cuya pantalla todavía no existe, con la tarea que la implementa. Los enlaces a estas rutas no se muestran (llevarían a
 * «No encontramos esta página» o a un marcador). Al implementar la pantalla se quita la ruta de aquí; la prueba
 * `rutasPendientes.test.tsx` falla si una ruta ya tiene pantalla y sigue anotada, y con ello los enlaces vuelven a mostrarse.
 */
export const RUTAS_PENDIENTES: Readonly<Record<string, string>> = {}

/** Indica si una ruta ya tiene su pantalla y, por tanto, puede mostrarse un enlace hacia ella. */
export function enlaceDisponible(ruta: string): boolean {
  return !Object.hasOwn(RUTAS_PENDIENTES, ruta)
}
