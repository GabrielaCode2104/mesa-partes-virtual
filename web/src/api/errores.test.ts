import { describe, expect, it } from 'vitest'
import {
  CODIGO_SIN_CONEXION,
  ErrorDeApi,
  MENSAJES_POR_CODIGO,
  MENSAJE_DE_CAMPO_INVALIDO,
  MENSAJE_GENERICO,
  MENSAJE_SIN_CONEXION,
  aErrorDeApi,
  aplicarErroresDeCampo,
  errorSinConexion,
  mensajeParaCodigo,
} from './errores'

// Códigos de error que openapi.yaml documenta como `codigo` estable de un Problema.
const CODIGOS_DEL_CONTRATO = [
  'accion_no_permitida',
  'aceptacion_requerida',
  'area_duplicada',
  'casilla_existente',
  'codigo_invalido',
  'codigo_vencido',
  'contrasena_insegura',
  'contraste_insuficiente',
  'correo_no_disponible',
  'credenciales_invalidas',
  'cuenta_bloqueada',
  'demasiadas_solicitudes',
  'dia_inhabil_duplicado',
  'dni_ya_registrado',
  'fecha_pasada',
  'horario_invalido',
  'institucion_con_administrador',
  'institucion_no_disponible',
  'institucion_no_encontrada',
  'intentos_agotados',
  'invitacion_invalida',
  'invitacion_no_corresponde',
  'logotipo_demasiado_grande',
  'logotipo_dimensiones_invalidas',
  'logotipo_formato_invalido',
  'logotipo_proporcion_invalida',
  'origen_no_disponible',
  'no_autenticado',
  'no_encontrado',
  'prohibido',
  'segundo_factor_obligatorio',
  'sin_casilla',
  'subdominio_en_uso',
  'subdominio_reservado',
  'token_invalido',
  'validacion',
  'worker_no_configurado',
]

function respuesta(estado: number, encabezados: Record<string, string> = {}): Response {
  return new Response(null, { status: estado, headers: encabezados })
}

describe('mensajes por código', () => {
  it.each(CODIGOS_DEL_CONTRATO)('el código %s tiene un mensaje propio en español', (codigo) => {
    const mensaje = mensajeParaCodigo(codigo)
    expect(mensaje).not.toBe(MENSAJE_GENERICO)
    expect(mensaje.length).toBeGreaterThan(10)
  })

  it('los códigos del Worker llevan los mensajes que fija el contrato (P056)', () => {
    expect(mensajeParaCodigo('worker_no_configurado')).toBe('El servicio no está disponible por ahora. Inténtelo de nuevo en unos minutos.')
    expect(mensajeParaCodigo('origen_no_disponible')).toBe('No pudimos comunicarnos con el servicio. Inténtelo de nuevo en unos minutos.')
  })

  it('cada causa del rechazo del logotipo tiene su mensaje en usted, con las cifras permitidas', () => {
    expect(mensajeParaCodigo('logotipo_formato_invalido')).toBe(
      'El logotipo debe ser una imagen PNG, JPEG o WebP. No se aceptan otros formatos, como SVG. Elija otro archivo.',
    )
    expect(mensajeParaCodigo('logotipo_dimensiones_invalidas')).toBe(
      'El logotipo debe medir como máximo 1024 × 1024 píxeles. Elija una imagen más pequeña.',
    )
    expect(mensajeParaCodigo('logotipo_proporcion_invalida')).toBe(
      'El logotipo debe ser cuadrado o casi cuadrado, con una proporción de hasta 5 a 4. Elija otra imagen.',
    )
    expect(mensajeParaCodigo('logotipo_demasiado_grande')).toContain('1 MB')
  })

  it('el código antiguo logotipo_invalido ya no existe en el contrato', () => {
    expect(mensajeParaCodigo('logotipo_invalido')).toBe(MENSAJE_GENERICO)
  })

  it('un código desconocido o ausente usa el mensaje genérico', () => {
    expect(mensajeParaCodigo('codigo_que_no_existe')).toBe(MENSAJE_GENERICO)
    expect(mensajeParaCodigo(undefined)).toBe(MENSAJE_GENERICO)
    expect(mensajeParaCodigo('constructor')).toBe(MENSAJE_GENERICO)
  })

  it('los mensajes de inicio de sesión no revelan si un DNI o un correo existen', () => {
    expect(mensajeParaCodigo('credenciales_invalidas')).not.toMatch(/no existe|no está registrado/i)
    expect(mensajeParaCodigo('cuenta_bloqueada')).not.toMatch(/no existe|no está registrado/i)
  })

  it('el registro sí dice que el DNI ya tiene casilla (FR-049) pero nunca muestra datos del titular', () => {
    expect(mensajeParaCodigo('dni_ya_registrado')).toMatch(/Ya existe una casilla con este DNI/)
    expect(mensajeParaCodigo('dni_ya_registrado')).not.toMatch(/\d{8}|@/)
    expect(mensajeParaCodigo('correo_no_disponible')).not.toMatch(/\d{8}|@/)
  })

  it('ningún mensaje contiene datos personales ni llaves de plantilla', () => {
    for (const mensaje of Object.values(MENSAJES_POR_CODIGO)) {
      expect(mensaje).not.toMatch(/\d{8}|@|\{|\}/)
    }
  })
})

describe('aErrorDeApi', () => {
  it('usa el código del cuerpo problem+json y su mensaje en español', () => {
    const error = aErrorDeApi(respuesta(401), {
      type: 'about:blank',
      title: 'No autorizado',
      status: 401,
      codigo: 'credenciales_invalidas',
    })

    expect(error).toBeInstanceOf(ErrorDeApi)
    expect(error.estado).toBe(401)
    expect(error.codigo).toBe('credenciales_invalidas')
    expect(error.message).toBe(MENSAJES_POR_CODIGO['credenciales_invalidas'])
  })

  it('conserva los errores por campo y entrega su mensaje', () => {
    const error = aErrorDeApi(respuesta(422), {
      type: 'about:blank',
      title: 'Validación',
      status: 422,
      codigo: 'validacion',
      errores: [{ campo: 'contrasena', codigo: 'contrasena_insegura' }],
    })

    expect(error.mensajeDelCampo('contrasena')).toBe(MENSAJES_POR_CODIGO['contrasena_insegura'])
    expect(error.mensajeDelCampo('dni')).toBeUndefined()
  })

  it('T504: aplicarErroresDeCampo marca los campos del formulario que conoce, con el foco solo en el primero', () => {
    const marcados: { campo: string; mensaje: string | undefined; foco: boolean | undefined }[] = []
    const marcar = (campo: string, error: { message?: string }, opciones?: { shouldFocus: boolean }) => {
      marcados.push({ campo, mensaje: error.message, foco: opciones?.shouldFocus })
    }
    const error = new ErrorDeApi(422, 'validacion', [
      { campo: 'primerAdministrador.correo', codigo: 'correo_no_disponible' },
      { campo: 'desconocido', codigo: 'x' },
      { campo: 'nombre', codigo: 'texto_raro' },
    ])

    expect(aplicarErroresDeCampo(error, marcar, ['nombre', 'correo'])).toBe(true)
    expect(marcados).toEqual([
      { campo: 'correo', mensaje: MENSAJES_POR_CODIGO['correo_no_disponible'], foco: true },
      { campo: 'nombre', mensaje: MENSAJE_DE_CAMPO_INVALIDO, foco: false },
    ])
  })

  it('T504: sin errores por campo conocidos no marca nada y deja el aviso general', () => {
    const marcar = () => {
      throw new Error('no debía marcar')
    }

    expect(aplicarErroresDeCampo(new ErrorDeApi(422, 'validacion'), marcar, ['nombre'])).toBe(false)
    expect(aplicarErroresDeCampo(new Error('x'), marcar, ['nombre'])).toBe(false)
    expect(aplicarErroresDeCampo(new ErrorDeApi(422, 'validacion', [{ campo: 'otro' }]), marcar, ['nombre'])).toBe(false)
  })

  it('un cuerpo que no es un Problema conserva solo el estado y usa el mensaje genérico', () => {
    const error = aErrorDeApi(respuesta(502), '<html>Bad gateway</html>')

    expect(error.estado).toBe(502)
    expect(error.codigo).toBe('desconocido')
    expect(error.message).toBe(MENSAJE_GENERICO)
  })

  it('una respuesta 429 sin cuerpo se trata como demasiadas solicitudes y lee Retry-After', () => {
    const error = aErrorDeApi(respuesta(429, { 'Retry-After': '45' }), undefined)

    expect(error.codigo).toBe('demasiadas_solicitudes')
    expect(error.reintentarEnSegundos).toBe(45)
  })

  it('ignora un Retry-After inválido', () => {
    expect(aErrorDeApi(respuesta(429, { 'Retry-After': 'pronto' }), undefined).reintentarEnSegundos).toBeUndefined()
  })
})

describe('errorSinConexion', () => {
  it('tiene estado 0, el código sin_conexion y un mensaje en español', () => {
    const error = errorSinConexion()

    expect(error.estado).toBe(0)
    expect(error.codigo).toBe(CODIGO_SIN_CONEXION)
    expect(error.message).toBe(MENSAJE_SIN_CONEXION)
  })
})

/** RNF-16 (T153): ningún mensaje es genérico ni muestra códigos técnicos; todos dicen qué ocurrió y qué puede hacer la persona. */
describe('mensajes de error (RNF-16)', () => {
  const TODOS = [...Object.entries(MENSAJES_POR_CODIGO), ['desconocido', MENSAJE_GENERICO] as const]

  /** Una oración dice qué ocurrió y otra qué hacer: se exigen al menos dos. */
  const oraciones = (texto: string) => texto.split(/[.?!»](?:\s+|$)/).filter((parte) => parte.trim().length > 0)

  it.each(TODOS)('%s dice qué ocurrió y qué puede hacer la persona (al menos dos oraciones)', (_codigo, mensaje) => {
    expect(oraciones(mensaje).length, mensaje).toBeGreaterThanOrEqual(2)
  })

  it.each(TODOS)('%s no muestra códigos técnicos ni palabras de programador', (_codigo, mensaje) => {
    expect(mensaje).not.toMatch(/\b[a-z]+_[a-z_]+\b/)
    expect(mensaje).not.toMatch(/\b[1-5]\d\d\b/)
    expect(mensaje).not.toMatch(/exception|excepci[oó]n|undefined|null|stack|\bhttp\b|\bapi\b|json/i)
  })

  it('el mensaje de un DNI ya registrado explica la situación y orienta a las dos salidas', () => {
    expect(mensajeParaCodigo('dni_ya_registrado')).toBe(
      'Ya existe una casilla con este DNI en esta institución. Si es suya, inicie sesión o recupere su contraseña. Si usted no la creó, comuníquese con la institución.',
    )
  })

  it('el mensaje de un correo no disponible pide usar otro', () => {
    expect(mensajeParaCodigo('correo_no_disponible')).toContain('Use otro correo')
  })

  it('T448: sin permiso tiene su propio mensaje en lenguaje simple, con usted y sin dos puntos en medio', () => {
    const mensaje = mensajeParaCodigo('sin_permiso')

    expect(mensaje).not.toBe(MENSAJE_GENERICO)
    expect(mensaje).not.toMatch(/inesperado/)
    expect(mensaje).toMatch(/\b(su|usted)\b/i)
    expect(mensaje).not.toMatch(/[:;]/)
  })
})
