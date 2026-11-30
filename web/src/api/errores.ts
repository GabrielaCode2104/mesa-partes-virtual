/*
 * Errores de la API (T069, RNF-12). La API responde con application/problem+json (RFC 9457) y un campo `codigo`
 * estable; la interfaz traduce ese código a un mensaje en español. Los mensajes no incluyen datos personales y los de
 * seguridad no revelan si un DNI o un correo existen.
 */

/** Cuerpo de un error de la API (esquema `Problema` de openapi.yaml). */
export interface Problema {
  type: string
  title: string
  status: number
  detail?: string
  codigo: string
  errores?: { campo?: string; codigo?: string }[]
}

/**
 * Mensaje cuando la API responde con un código que la interfaz no conoce. Cumple RNF-16 como el resto: dice qué ocurrió y qué
 * puede hacer la persona, sin mostrar códigos técnicos.
 */
export const MENSAJE_GENERICO =
  'No pudimos completar la operación porque ocurrió un problema inesperado de nuestro lado. Espere unos minutos e inténtelo de nuevo; si sigue igual, comuníquese con la institución.'

/** Mensaje cuando no hay respuesta de la API (sin red, corte o tiempo agotado). */
export const MENSAJE_SIN_CONEXION = 'No pudimos conectarnos. Revise su conexión a internet e inténtelo de nuevo.'

/** Mensajes en español por código de error. */
export const MENSAJES_POR_CODIGO: Readonly<Record<string, string>> = {
  sin_conexion: MENSAJE_SIN_CONEXION,
  validacion: 'Algunos datos no son válidos. Revise los campos marcados y corríjalos para continuar.',
  no_autenticado: 'Su sesión no está activa. Inicie sesión para continuar.',
  prohibido: 'Su cuenta no tiene permiso para hacer esto. Si cree que es un error, pida ayuda al administrador de su institución.',
  accion_no_permitida: 'Esta acción no se puede realizar en este momento. Vuelva a la pantalla anterior y elija otra opción.',
  no_encontrado: 'No encontramos lo que busca. Puede que ya no exista: vuelva al inicio e inténtelo de nuevo.',
  demasiadas_solicitudes: 'Hizo demasiados intentos. Espere un momento e inténtelo de nuevo.',

  // Los emite el Worker de Cloudflare, no la API (contrato, esquema Problema).
  worker_no_configurado: 'El servicio no está disponible por ahora. Inténtelo de nuevo en unos minutos.',
  origen_no_disponible: 'No pudimos comunicarnos con el servicio. Inténtelo de nuevo en unos minutos.',

  // Institución (FR-004, FR-005).
  institucion_no_encontrada: 'No encontramos esta institución. Verifique la dirección que le entregaron.',
  institucion_no_disponible: 'Esta institución no está disponible por ahora. Inténtelo más tarde o comuníquese con ella.',
  institucion_con_administrador: 'Esta institución ya tiene un administrador. No hace falta reenviar la invitación.',
  subdominio_en_uso: 'Esa dirección ya está en uso. Elija otra.',
  subdominio_reservado: 'Esa dirección está reservada. Elija otra.',
  logotipo_invalido: 'El logotipo debe ser una imagen PNG, JPEG o WebP válida. Elija otro archivo.',
  logotipo_demasiado_grande: 'El logotipo supera el tamaño permitido de 1 MB. Elija una imagen más liviana.',
  contraste_insuficiente: 'El color elegido tiene poco contraste con el fondo. Elija uno más oscuro.',

  // Registro y verificación (FR-007 a FR-015).
  dni_ya_registrado:
    'Ya existe una casilla con este DNI en esta institución. Si es suya, inicie sesión o recupere su contraseña. Si usted no la creó, comuníquese con la institución.',
  correo_no_disponible: 'Ese correo electrónico no está disponible. Use otro correo e inténtelo de nuevo.',
  contrasena_insegura: 'La contraseña es muy común o débil. Use una más larga y difícil de adivinar.',
  aceptacion_requerida: 'Falta marcar una o más declaraciones. Márquelas todas para continuar.',
  codigo_invalido: 'El código no es correcto. Revíselo e inténtelo de nuevo.',
  codigo_vencido: 'El código venció. Solicite uno nuevo.',
  intentos_agotados: 'Superó el número de intentos. Solicite un código nuevo.',

  // Inicio de sesión y segundo factor (FR-018 a FR-023). No revelan si el DNI existe.
  credenciales_invalidas: 'El DNI o la contraseña no son correctos. Revíselos e inténtelo de nuevo, o use «¿Olvidó su contraseña?».',
  cuenta_bloqueada:
    'Su cuenta está bloqueada por unos minutos tras varios intentos fallidos. Espere 15 minutos e inténtelo de nuevo, o recupere su contraseña.',
  segundo_factor_obligatorio: 'Su cuenta requiere la verificación en dos pasos. Actívela para continuar.',
  token_invalido: 'El enlace no es válido o ya venció. Solicite uno nuevo.',
  sin_segundo_factor:
    'La persona no tiene la verificación en dos pasos activa, así que no hay nada que restablecer. Revise que sea la cuenta correcta.',
  varios_administradores:
    'La institución tiene varios administradores, así que la plataforma no restablece el segundo factor de ninguno. Pida a otro administrador de la institución que lo haga desde su panel, en Personal.',

  // Casilla (FR-016).
  casilla_existente: 'Ya tiene una casilla electrónica activa. Inicie sesión para usarla.',
  sin_casilla: 'Todavía no tiene una casilla electrónica. Si cree que es un error, comuníquese con su institución.',

  // Invitaciones (FR-028, FR-048).
  invitacion_invalida: 'La invitación no es válida o ya venció. Pida una nueva a su institución.',
  invitacion_no_corresponde: 'Esta invitación no corresponde a su cuenta. Inicie sesión con la cuenta invitada.',

  // Administración de la institución (FR-027 a FR-031).
  area_duplicada: 'Ya existe un área con ese nombre. Elija otro nombre.',
  horario_invalido: 'El horario no es válido. Revise que los tramos no se solapen y que el cierre sea posterior a la apertura.',
  dia_inhabil_duplicado: 'Ese día inhábil ya está registrado. Elija otra fecha.',
  fecha_pasada: 'La fecha no puede ser anterior a hoy. Elija hoy o una fecha futura.',
}

/** Mensaje en español para un código de error; si no se conoce, un mensaje genérico. */
export function mensajeParaCodigo(codigo: string | undefined): string {
  if (codigo !== undefined && Object.hasOwn(MENSAJES_POR_CODIGO, codigo)) {
    return MENSAJES_POR_CODIGO[codigo] ?? MENSAJE_GENERICO
  }
  return MENSAJE_GENERICO
}

/** Error de la API con su estado HTTP, su código estable y el mensaje en español para mostrar. */
export class ErrorDeApi extends Error {
  readonly estado: number
  readonly codigo: string
  /** Errores por campo (`campo` y `codigo`) cuando la API valida un formulario. */
  readonly errores: readonly { campo?: string; codigo?: string }[]
  /** Segundos de espera indicados por `Retry-After` en una respuesta 429. */
  readonly reintentarEnSegundos: number | undefined

  constructor(estado: number, codigo: string, errores: Problema['errores'] = [], reintentarEnSegundos?: number) {
    super(mensajeParaCodigo(codigo))
    this.name = 'ErrorDeApi'
    this.estado = estado
    this.codigo = codigo
    this.errores = errores
    this.reintentarEnSegundos = reintentarEnSegundos
  }

  /** Mensaje en español de un error de un campo concreto, si la API lo informó. */
  mensajeDelCampo(campo: string): string | undefined {
    const error = this.errores.find((e) => e.campo === campo)
    return error?.codigo === undefined ? undefined : mensajeParaCodigo(error.codigo)
  }
}

/** Código con el que se identifica un fallo de red (sin respuesta de la API). */
export const CODIGO_SIN_CONEXION = 'sin_conexion'

function esProblema(valor: unknown): valor is Problema {
  return (
    typeof valor === 'object' &&
    valor !== null &&
    'codigo' in valor &&
    typeof (valor as { codigo: unknown }).codigo === 'string'
  )
}

/**
 * Convierte una respuesta de error en un `ErrorDeApi`. Usa el `codigo` del cuerpo; si el cuerpo no es un `Problema`
 * (por ejemplo, una página de error del proxy) conserva solo el estado HTTP.
 */
export function aErrorDeApi(respuesta: Response, cuerpo: unknown): ErrorDeApi {
  const espera = Number(respuesta.headers.get('Retry-After'))
  const reintentar = Number.isFinite(espera) && espera > 0 ? espera : undefined
  if (esProblema(cuerpo)) {
    return new ErrorDeApi(respuesta.status, cuerpo.codigo, cuerpo.errores, reintentar)
  }
  return new ErrorDeApi(respuesta.status, respuesta.status === 429 ? 'demasiadas_solicitudes' : 'desconocido', [], reintentar)
}

/** Error cuando no hubo respuesta de la API. */
export function errorSinConexion(): ErrorDeApi {
  return new ErrorDeApi(0, CODIGO_SIN_CONEXION)
}
