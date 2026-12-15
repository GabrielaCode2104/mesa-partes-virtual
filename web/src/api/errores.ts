/*
 * Errores de la API (T069, RNF-12). La API responde con application/problem+json (RFC 9457) y un campo `codigo`
 * estable; la interfaz traduce ese código a un mensaje en español. Los mensajes no incluyen datos personales y los de
 * seguridad no revelan si un DNI o un correo existen.
 */
import { enMegabytes, LOGOTIPO_BYTES_MAXIMOS, LOGOTIPO_LADO_MAXIMO } from '../reglasDelServidor'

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
  'No pudimos completar la operación porque ocurrió un problema inesperado de nuestro lado. Espere unos minutos e inténtelo de nuevo. Si sigue igual, comuníquese con la institución.'

/** Mensaje cuando no hay respuesta de la API (sin red, corte o tiempo agotado). */
export const MENSAJE_SIN_CONEXION = 'No pudimos conectarnos. Revise su conexión a internet e inténtelo de nuevo.'

/** Mensajes en español por código de error. */
export const MENSAJES_POR_CODIGO: Readonly<Record<string, string>> = {
  sin_conexion: MENSAJE_SIN_CONEXION,
  // T522 (FR-336): la consulta superó el tiempo máximo de carga; el cliente la corta y la persona puede reintentar.
  tiempo_agotado: 'La respuesta tardó demasiado en llegar. Revise su conexión e inténtelo de nuevo.',
  validacion: 'Algunos datos no son válidos. Revise los campos marcados y corríjalos para continuar.',
  no_autenticado: 'Su sesión no está activa. Inicie sesión para continuar.',
  prohibido: 'Su cuenta no tiene permiso para hacer esto. Si cree que es un error, pida ayuda al administrador de su institución.',
  // T448: lo devuelve la API cuando el rol o el área de la persona no permiten la acción o la bandeja.
  sin_permiso:
    'Su rol o su área no permiten esta acción en este expediente. Vuelva a su bandeja y elija otra opción. Si cree que es un error, pida ayuda al administrador de su institución.',
  accion_no_permitida: 'Esta acción no se puede realizar en este momento. Vuelva a la pantalla anterior y elija otra opción.',
  no_encontrado: 'No encontramos lo que busca. Puede que ya no exista. Vuelva al inicio e inténtelo de nuevo.',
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
  // Causas del rechazo del logotipo por el servidor (enmienda 28, P162); el navegador ya lo ajusta, esta es la segunda barrera.
  logotipo_formato_invalido: 'El logotipo debe ser una imagen PNG, JPEG o WebP. No se aceptan otros formatos, como SVG. Elija otro archivo.',
  logotipo_dimensiones_invalidas: `El logotipo debe medir como máximo ${LOGOTIPO_LADO_MAXIMO} × ${LOGOTIPO_LADO_MAXIMO} píxeles. Elija una imagen más pequeña.`,
  logotipo_proporcion_invalida: 'El logotipo debe ser cuadrado o casi cuadrado, con una proporción de hasta 5 a 4. Elija otra imagen.',
  logotipo_demasiado_grande: `El logotipo supera el tamaño permitido de ${enMegabytes(LOGOTIPO_BYTES_MAXIMOS)} MB. Elija una imagen más liviana.`,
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
  credenciales_invalidas: 'El DNI o la contraseña no son correctos. Revíselos e inténtelo de nuevo, o use «Olvidé mi contraseña».',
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

  // Trámites del TUPA y presentación (módulo 2, FR-201 a FR-264). Los mismos textos que entrega la API.
  tramite_no_disponible: 'El trámite ya no está disponible para presentar. Elija otro trámite de la lista o consulte con la institución.',
  horario_requerido:
    'La institución aún no tiene un horario de atención y los plazos se cuentan con ese horario. Configure el horario de atención antes de continuar.',
  horario_con_tramites_activos:
    'No se puede dejar a la institución sin horario de atención mientras tenga trámites activos. Desactive esos trámites antes de quitar el horario.',
  archivo_no_permitido: 'El archivo no tiene un formato permitido. Revise los formatos que acepta el requisito y vuelva a intentarlo.',
  archivo_demasiado_grande: 'El archivo supera el tamaño máximo permitido. Reduzca su tamaño y vuelva a intentarlo.',
  limite_de_archivos: 'Se alcanzó el número máximo de archivos para este requisito. Quite uno antes de agregar otro.',
  requisito_faltante: 'Falta adjuntar un documento obligatorio. Adjunte todos los documentos que pide el trámite y vuelva a intentarlo.',
  beneficiario_invalido: 'Los datos del estudiante están incompletos o no son válidos. Revise el número de documento y los nombres.',
  dni_igual_al_solicitante: 'El documento del estudiante es el mismo que el suyo. Elija la opción «Para mí» si el trámite es para usted.',
  declaracion_requerida: 'Debe aceptar la declaración de veracidad para continuar. Marque la casilla de la declaración y vuelva a intentarlo.',
  pagos_no_habilitados: 'La institución aún no habilitó el pago en línea. Intente de nuevo más tarde o consulte con la institución.',
  pago_no_pendiente: 'Este expediente no tiene un pago pendiente. Revise el estado de su expediente en la casilla.',
  credenciales_pago_invalidas: 'Mercado Pago no reconoció las credenciales ingresadas. Revise los datos y vuelva a intentarlo.',
  firma_invalida: 'La notificación de pago no se pudo verificar y se descartó. No se cambió ningún dato.',
  transicion_no_permitida: 'Esa acción no está permitida para el estado actual del expediente. Actualice la pantalla y revise su estado.',
  conflicto_de_estado: 'Otra persona cambió este expediente mientras usted lo revisaba. Actualice la pantalla y vuelva a intentarlo.',
  area_sin_personal: 'Nadie atiende esa área en este momento. Elija otra área o pida al administrador que asigne a alguien.',
  expediente_propio: 'No puede gestionar un expediente propio ni uno presentado para usted. Pida a otra persona del personal que lo atienda.',
  documento_de_respuesta_requerido: 'Falta el documento de respuesta. Adjunte el documento antes de continuar.',
  // T447 (enmienda 23, FR-304): la huella recalculada del documento no coincide con la de la firma.
  documento_alterado:
    'El documento firmado cambió después de la firma y no se puede notificar. Devuelva el expediente para que se vuelva a firmar.',
  reembolso_no_permitido: 'No se puede solicitar este reembolso porque ya se solicitó o ya se realizó. Revise el estado del pago.',
  tramite_duplicado: 'Ya existe un trámite con ese nombre en la institución. Elija otro nombre.',
  // P120: Mercado Pago no respondió al iniciar el pago o al verificar las credenciales (503).
  pasarela_no_disponible: 'No pudimos comunicarnos con Mercado Pago. No se realizó ningún cobro. Intente de nuevo en unos minutos.',
  pago_no_disponible: 'No pudimos consultar el estado del pago en Mercado Pago. No se cambió nada. Inténtelo de nuevo en unos minutos.',
  // T478 (enmienda 31): el almacenamiento de documentos no respondió (503); no se guardó nada.
  almacenamiento_no_disponible: 'No pudimos guardar o leer el documento en este momento. Inténtelo de nuevo en unos minutos.',
  area_invalida: 'Elija un área activa de la institución. Hágalo para el trámite y para cada paso de la ruta.',
  nombre_invalido: 'El nombre del trámite no es válido. Use un nombre de al menos 3 letras y no demasiado largo.',
  descripcion_invalida: 'Falta la descripción o es demasiado larga. Escriba una descripción breve del trámite.',
  plazo_invalido: 'El plazo no es válido. Escriba un número entero de días hábiles mayor que cero.',
  sin_requisitos: 'El trámite no tiene requisitos. Agregue al menos un requisito.',
  requisito_invalido: 'Un requisito no está completo. Escriba su texto y, si se adjunta, el nombre del documento.',
  sin_ruta: 'El trámite no tiene ruta. Agregue al menos un paso a la ruta del trámite.',
  paso_invalido: 'Un paso de la ruta no está completo. Elija un área y una acción para cada paso.',
  monto_negativo: 'El costo no puede ser negativo. Escriba un costo de cero o más.',
  monto_con_mas_de_dos_decimales: 'El costo tiene demasiados decimales. Escriba el costo con hasta dos decimales.',
  monto_demasiado_grande: 'El costo supera el máximo permitido. Escriba un costo menor.',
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
  /** Datos adicionales del problema, como la lista de trámites activos del 409 `horario_con_tramites_activos` (FR-264). */
  readonly extensiones: Readonly<Record<string, unknown>>

  constructor(
    estado: number,
    codigo: string,
    errores: Problema['errores'] = [],
    reintentarEnSegundos?: number,
    extensiones: Readonly<Record<string, unknown>> = {},
  ) {
    super(mensajeParaCodigo(codigo))
    this.name = 'ErrorDeApi'
    this.estado = estado
    this.codigo = codigo
    this.errores = errores
    this.reintentarEnSegundos = reintentarEnSegundos
    this.extensiones = extensiones
  }

  /** Mensaje en español de un error de un campo concreto, si la API lo informó. */
  mensajeDelCampo(campo: string): string | undefined {
    const error = this.errores.find((e) => e.campo === campo)
    return error?.codigo === undefined ? undefined : mensajeParaCodigo(error.codigo)
  }
}

/** Mensaje de un campo que la API rechazó con un código que la interfaz no traduce (RNF-16: dice qué hacer, sin códigos técnicos). */
export const MENSAJE_DE_CAMPO_INVALIDO = 'Este dato no es válido. Revíselo y corríjalo.'

/**
 * Marca en el formulario cada campo que la API rechazó en un `422 validacion` (T504, FR-320, principio VII): el mensaje queda
 * junto al campo, el campo queda inválido y el foco va al primero. Los errores de campos que el formulario no tiene se ignoran
 * aquí y los atiende el aviso general. Devuelve si marcó algún campo; si no, quien llama muestra el aviso general.
 */
export function aplicarErroresDeCampo<Campo extends string>(
  error: unknown,
  marcar: (campo: Campo, error: { type: string; message: string }, opciones?: { shouldFocus: boolean }) => void,
  camposDelFormulario: readonly Campo[],
): boolean {
  if (!(error instanceof ErrorDeApi)) {
    return false
  }
  const marcados = new Set<Campo>()
  for (const { campo: ruta, codigo } of error.errores) {
    const nombre = ruta?.split('.').pop()?.toLowerCase()
    const campo = camposDelFormulario.find((c) => c.toLowerCase() === nombre)
    if (campo === undefined || marcados.has(campo)) {
      continue
    }
    const mensaje = codigo !== undefined && Object.hasOwn(MENSAJES_POR_CODIGO, codigo) ? mensajeParaCodigo(codigo) : MENSAJE_DE_CAMPO_INVALIDO
    marcar(campo, { type: 'servidor', message: mensaje }, { shouldFocus: marcados.size === 0 })
    marcados.add(campo)
  }
  return marcados.size > 0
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
    const { type: _tipo, title: _titulo, status: _estado, detail: _detalle, codigo: _codigo, errores: _errores, ...extensiones } = cuerpo
    return new ErrorDeApi(respuesta.status, cuerpo.codigo, cuerpo.errores, reintentar, extensiones)
  }
  return new ErrorDeApi(respuesta.status, respuesta.status === 429 ? 'demasiadas_solicitudes' : 'desconocido', [], reintentar)
}

/** Error cuando no hubo respuesta de la API. */
export function errorSinConexion(): ErrorDeApi {
  return new ErrorDeApi(0, CODIGO_SIN_CONEXION)
}

/** Código con el que se identifica una consulta que superó el tiempo máximo de carga (T522, FR-336). */
export const CODIGO_TIEMPO_AGOTADO = 'tiempo_agotado'

/** Error cuando la API no respondió dentro del tiempo máximo de carga. */
export function errorTiempoAgotado(): ErrorDeApi {
  return new ErrorDeApi(0, CODIGO_TIEMPO_AGOTADO)
}
