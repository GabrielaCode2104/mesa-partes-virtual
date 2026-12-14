import { describe, expect, it } from 'vitest'
import { aErrorDeApi, MENSAJE_GENERICO, mensajeParaCodigo } from './errores'

/** Los 21 códigos nuevos del contrato del módulo 2 (con `tramite_duplicado`, P112, y `pasarela_no_disponible`, P120) más los del dominio de trámites que la API puede devolver (T233, RNF-16). */
const CODIGOS_DEL_MODULO_2 = [
  'tramite_no_disponible', 'horario_requerido', 'horario_con_tramites_activos', 'archivo_no_permitido', 'archivo_demasiado_grande',
  'limite_de_archivos', 'requisito_faltante', 'beneficiario_invalido', 'dni_igual_al_solicitante', 'declaracion_requerida',
  'pagos_no_habilitados', 'pago_no_pendiente', 'credenciales_pago_invalidas', 'firma_invalida', 'transicion_no_permitida',
  'conflicto_de_estado', 'expediente_propio', 'documento_de_respuesta_requerido', 'reembolso_no_permitido', 'tramite_duplicado',
  'pasarela_no_disponible', 'area_invalida', 'nombre_invalido', 'descripcion_invalida', 'plazo_invalido', 'sin_requisitos', 'requisito_invalido',
  'sin_ruta', 'paso_invalido', 'monto_negativo', 'monto_con_mas_de_dos_decimales', 'monto_demasiado_grande',
  'area_sin_personal', // enmienda 19 (FR-293)
  'documento_alterado', // enmienda 23 (FR-304)
  'almacenamiento_no_disponible', // enmienda 31 (T478)
]

describe('errores del módulo 2 (T233)', () => {
  it.each(CODIGOS_DEL_MODULO_2)('el código %s tiene su mensaje en español y no usa el genérico', (codigo) => {
    const mensaje = mensajeParaCodigo(codigo)

    expect(mensaje).not.toBe(MENSAJE_GENERICO)
    expect(mensaje).toMatch(/^[A-ZÁÉÍÓÚÑ¿«].*[.?]$/su)
    expect(mensaje).not.toMatch(/\{|\}|undefined|null/)
  })

  it('el mensaje de pasarela no disponible aclara que no hubo cobro y que puede reintentar (P120)', () => {
    expect(mensajeParaCodigo('pasarela_no_disponible')).toBe(
      'No pudimos comunicarnos con Mercado Pago. No se realizó ningún cobro. Intente de nuevo en unos minutos.')
  })

  it('T478: almacenamiento_no_disponible tiene el mismo mensaje que entrega la API (enmienda 31)', () => {
    expect(mensajeParaCodigo('almacenamiento_no_disponible')).toBe(
      'No pudimos guardar o leer el documento en este momento. Inténtelo de nuevo en unos minutos.')
  })

  it('T446: documento_alterado tiene el mismo mensaje que entrega la API (enmienda 23, FR-304)', () => {
    expect(mensajeParaCodigo('documento_alterado')).toBe(
      'El documento firmado cambió después de la firma y no se puede notificar. Devuelva el expediente para que se vuelva a firmar.')
  })

  it('el mensaje de horario requerido dice cómo corregirlo', () => {
    expect(mensajeParaCodigo('horario_requerido')).toContain('Configure el horario de atención')
  })

  it('conserva los datos adicionales del problema (la lista de trámites activos del 409) sin tocar los campos estándar', () => {
    const respuesta = new Response(null, { status: 409 })
    const cuerpo = {
      type: 'about:blank',
      title: 'x',
      status: 409,
      codigo: 'horario_con_tramites_activos',
      totalTramitesActivos: 3,
      tramitesActivos: [{ id: 'a', nombre: 'Traslado' }],
    }

    const error = aErrorDeApi(respuesta, cuerpo)

    expect(error.codigo).toBe('horario_con_tramites_activos')
    expect(error.extensiones).toEqual({ totalTramitesActivos: 3, tramitesActivos: [{ id: 'a', nombre: 'Traslado' }] })
  })

  it('un problema sin datos adicionales tiene extensiones vacías', () => {
    const error = aErrorDeApi(new Response(null, { status: 404 }), { type: 'about:blank', title: 'x', status: 404, codigo: 'no_encontrado' })

    expect(error.extensiones).toEqual({})
  })
})
