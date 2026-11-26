import { describe, expect, it } from 'vitest'
import {
  CODIGO_SIN_CONEXION,
  ErrorDeApi,
  MENSAJES_POR_CODIGO,
  MENSAJE_GENERICO,
  MENSAJE_SIN_CONEXION,
  aErrorDeApi,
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
  'logotipo_invalido',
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

  it('un código desconocido o ausente usa el mensaje genérico', () => {
    expect(mensajeParaCodigo('codigo_que_no_existe')).toBe(MENSAJE_GENERICO)
    expect(mensajeParaCodigo(undefined)).toBe(MENSAJE_GENERICO)
    expect(mensajeParaCodigo('constructor')).toBe(MENSAJE_GENERICO)
  })

  it('los mensajes de seguridad no revelan si un DNI o un correo existen', () => {
    expect(mensajeParaCodigo('dni_ya_registrado')).toBe(mensajeParaCodigo('correo_no_disponible'))
    expect(mensajeParaCodigo('credenciales_invalidas')).not.toMatch(/no existe|no está registrado/i)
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
