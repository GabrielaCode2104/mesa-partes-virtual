/* Datos de ejemplo de las pruebas de la presentación (T245): un borrador de «Constancia de estudios» con sus requisitos. */

export const SOLICITUD = {
  id: 'r1',
  texto: 'Solicitud firmada',
  obligatorio: true,
  modalidad: 'adjuntar',
  nombreDocumento: 'Solicitud',
  condicion: 'siempre',
} as const

export const CARTA_PODER = {
  id: 'r2',
  texto: 'Carta poder simple',
  obligatorio: true,
  modalidad: 'adjuntar',
  nombreDocumento: 'Carta poder simple',
  condicion: 'representante_no_padre_madre',
} as const

export const SIN_DEUDAS = {
  id: 'r3',
  texto: 'Declaro no tener deudas con la institución',
  obligatorio: true,
  modalidad: 'declarar',
  condicion: 'siempre',
} as const

export const TRAMITE = {
  id: 't1',
  nombre: 'Constancia de estudios',
  descripcion: 'Documento que acredita los estudios.',
  costo: '0.00',
  plazoDiasHabiles: 3,
  area: 'Secretaría',
  requisitos: [SOLICITUD, CARTA_PODER, SIN_DEUDAS],
}

export const ADJUNTO = {
  id: 'a1',
  rol: 'requisito',
  requisitoId: 'r1',
  nombre: 'solicitud.pdf',
  tipoContenido: 'pdf',
  tamanoBytes: 1_048_576,
  sha256: 'a'.repeat(64),
  subidoEn: '2026-12-01T15:00:00Z',
} as const

/** Borrador en representación; la API ya filtra los requisitos según la relación (la carta poder solo con apoderado). */
export function borrador(relacion: 'propio' | 'padre' | 'madre' | 'apoderado', adjuntos: readonly object[] = [], costo = '0.00') {
  return {
    id: 'b1',
    tramite: { ...TRAMITE, costo },
    paraQuien: relacion === 'propio' ? 'propio' : 'representacion',
    relacion,
    requisitos: relacion === 'apoderado' ? [SOLICITUD, CARTA_PODER, SIN_DEUDAS] : [SOLICITUD, SIN_DEUDAS],
    adjuntos,
    expiraEn: '2026-12-02T15:00:00Z',
  }
}
