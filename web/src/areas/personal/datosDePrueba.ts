/*
 * Datos de ejemplo de las pruebas del área del personal (T284): la cuenta de cada rol, elementos de bandeja y un expediente de
 * gestión de «Constancia de estudios» con su ruta sugerida de tres pasos (mesa de partes, secretaría y dirección).
 */

export const AREA_MESA = 'a-mesa'
export const AREA_SECRETARIA = 'a-secretaria'
export const AREA_DIRECCION = 'a-direccion'
export const AREA_TESORERIA = 'a-tesoreria'

/** Áreas activas que la API entrega para elegir el destino, ya ordenadas por nombre. */
export const AREAS = {
  areas: [
    { id: AREA_DIRECCION, nombre: 'Dirección', atendida: true },
    { id: AREA_MESA, nombre: 'Mesa de partes', atendida: true },
    { id: AREA_SECRETARIA, nombre: 'Secretaría', atendida: true },
    { id: AREA_TESORERIA, nombre: 'Tesorería', atendida: true },
  ],
}

/** Las mismas áreas con Tesorería sin nadie que la atienda (enmienda 19, FR-293). */
export const AREAS_CON_TESORERIA_SIN_PERSONAL = {
  areas: AREAS.areas.map((area) => (area.id === AREA_TESORERIA ? { ...area, atendida: false } : area)),
}

export type RolDelPersonal = 'mesa_partes' | 'responsable_area' | 'director'

/** La cuenta de la sesión (`GET /cuenta`) de una persona del personal. */
export function cuenta(rol: RolDelPersonal) {
  return {
    dniEnmascarado: '4•••••56',
    nombres: 'Lucía Ayala Pariona',
    areaNombre: rol === 'mesa_partes' ? 'Mesa de partes' : rol === 'director' ? 'Dirección' : 'Secretaría',
    correoEnmascarado: 'l•••@ejemplo.pe',
    // Enmienda 30: el personal no tiene celular.
    segundoFactorActivo: true,
    roles: [rol],
  }
}

/** Un elemento de bandeja (esquema `BandejaElemento`); lo indicado reemplaza a lo de ejemplo. */
export function elemento(numero: string, cambios: Record<string, unknown> = {}) {
  return {
    id: `id-${numero}`,
    numero,
    tramite: 'Constancia de estudios',
    estado: 'en_revision',
    presentadoEn: '2026-12-01T15:00:00Z',
    venceEn: '2026-12-07T22:00:00Z',
    porVencer: false,
    vencido: false,
    beneficiario: 'Luis Quispe Ramos',
    version: 1,
    ...cambios,
  }
}

/** Una página de bandeja con su resumen. */
export function pagina(elementos: object[], cambios: Record<string, unknown> = {}) {
  return {
    elementos,
    total: elementos.length,
    pagina: 1,
    resumen: { enRevision: elementos.length, porVencer: 0, vencidos: 0, observados: 0 },
    ...cambios,
  }
}

export const REQUISITO_SOLICITUD = { clave: 'r1', texto: 'Solicitud firmada', nombreDocumento: 'Solicitud' }
export const REQUISITO_CARTA = { clave: 'r2', texto: 'Carta poder simple', nombreDocumento: 'Carta poder simple' }
export const REQUISITO_RELACION = {
  clave: 'relacion_estudiante',
  texto: 'Relación con el estudiante verificada con los registros de la institución',
}

export const ADJUNTO_SOLICITUD = {
  id: 'ad1',
  rol: 'requisito',
  requisitoId: 'r1',
  nombre: 'solicitud.pdf',
  tipoContenido: 'pdf',
  tamanoBytes: 1_048_576,
  sha256: 'a'.repeat(64),
  subidoEn: '2026-12-01T15:00:00Z',
}

export const ADJUNTO_CARTA = {
  id: 'ad2',
  rol: 'requisito',
  requisitoId: 'r2',
  nombre: 'carta-poder.pdf',
  tipoContenido: 'pdf',
  tamanoBytes: 524_288,
  sha256: 'b'.repeat(64),
  subidoEn: '2026-12-01T15:01:00Z',
}

export const ADJUNTO_RESPUESTA = {
  id: 'ad3',
  rol: 'respuesta' as const,
  nombre: 'respuesta.pdf',
  tipoContenido: 'pdf' as const,
  tamanoBytes: 262_144,
  sha256: 'c'.repeat(64),
  subidoEn: '2026-12-03T15:00:00Z',
}

const RUTA = (actual: 0 | 1 | 2) => [
  { areaId: AREA_MESA, area: 'Mesa de partes', accion: 'revisar_requisitos' },
  { areaId: AREA_SECRETARIA, area: 'Secretaría', accion: 'revisar_visto_bueno' },
  { areaId: AREA_DIRECCION, area: 'Dirección', accion: 'aprobar_firmar' },
].map((paso, indice) => ({ ...paso, estado: indice < actual ? 'hecho' : indice === actual ? 'actual' : 'pendiente' }))

/** La ruta de prueba con el paso `actual` indicado: 0 mesa de partes, 1 visto bueno de Secretaría y 2 aprobar y firmar de Dirección. */
export const rutaDeGestion = RUTA

const PRESENTADO = {
  secuencia: 1,
  accion: 'presentado',
  creadoEn: '2026-12-01T15:00:00Z',
  actor: 'Rosa Mendoza, Administrado',
  estadoNuevo: 'en_revision',
}

/** Un expediente en revisión, con la ruta en su primer paso y una representación (madre). */
export function expedienteDeGestion(cambios: Record<string, unknown> = {}) {
  return {
    id: 'e1',
    numero: '2026-000007',
    tramite: 'Constancia de estudios',
    estado: 'en_revision',
    version: 1,
    solicitante: { nombres: 'Rosa Mendoza', dniOculto: '4•••••56' },
    beneficiario: {
      nombres: 'Luis Quispe Ramos',
      dniOculto: '7•••••21',
      situacion: 'estudiante',
      gradoOAnioEgreso: '5.º de secundaria',
      relacion: 'madre',
    },
    presentadoEn: '2026-12-01T15:00:00Z',
    venceEn: '2026-12-07T22:00:00Z',
    plazoSuspendido: false,
    plazoSubsanacionDias: 2,
    ruta: RUTA(0),
    requisitosAVerificar: [REQUISITO_SOLICITUD, REQUISITO_RELACION],
    movimientos: [PRESENTADO],
    adjuntos: [ADJUNTO_SOLICITUD],
    accionesPermitidas: ['verificar_y_derivar', 'observar'],
    ...cambios,
  }
}

/** El expediente derivado a Secretaría, visto por la responsable de esa área. */
export function expedienteDerivado(cambios: Record<string, unknown> = {}) {
  return expedienteDeGestion({
    estado: 'derivado',
    version: 2,
    ruta: RUTA(1),
    requisitosAVerificar: [],
    movimientos: [
      PRESENTADO,
      {
        secuencia: 2,
        accion: 'derivado',
        creadoEn: '2026-12-02T15:00:00Z',
        actor: 'Carmen Soto, Mesa de partes',
        desde: 'Mesa de partes',
        hacia: 'Secretaría',
        estadoAnterior: 'en_revision',
        estadoNuevo: 'derivado',
        comentario: 'Atender con prioridad.',
        esDesvio: false,
      },
    ],
    accionesPermitidas: ['tomar', 'devolver'],
    ...cambios,
  })
}

const ENVIADO_A_APROBACION = {
  secuencia: 4,
  accion: 'enviado_a_aprobacion',
  creadoEn: '2026-12-03T15:30:00Z',
  actor: 'Carlos Huamaní Rojas, Responsable de área',
  desde: 'Secretaría',
  hacia: 'Dirección',
  estadoAnterior: 'en_atencion',
  estadoNuevo: 'para_aprobacion',
}

/** El expediente con su respuesta, enviado por Secretaría a aprobación y firma, visto por el director (pantalla 58, T299). */
export function expedienteParaAprobacion(cambios: Record<string, unknown> = {}) {
  return expedienteDeGestion({
    estado: 'para_aprobacion',
    version: 5,
    ruta: RUTA(2),
    requisitosAVerificar: [],
    movimientos: [PRESENTADO, ENVIADO_A_APROBACION],
    adjuntos: [ADJUNTO_SOLICITUD, ADJUNTO_RESPUESTA],
    accionesPermitidas: ['resolver', 'devolver'],
    ...cambios,
  })
}

/** La firma electrónica simple de la respuesta, comprobada contra el documento guardado (FR-246, FR-305). */
/** La etiqueta de la firma del director, congelada al firmar (T495, FR-326). */
export const ETIQUETA_DE_FIRMA = {
  texto: 'Firmado electrónicamente por Jorge Palomino Ccori, Director, Dirección',
  firmante: 'Jorge Palomino Ccori',
  cargo: 'Director',
  area: 'Dirección',
  firmadoEn: '2026-12-04T15:12:00Z',
  fechaYHora: '04/12/2026 10:12 a. m.',
  resultado: 'aprobado',
  sha256: 'c'.repeat(64),
  codigoDeVerificacion: 'K7M2-9QXA',
  leyenda: 'Firma electrónica simple. No es firma digital con certificado acreditado',
}

export const FIRMA = {
  etiqueta: ETIQUETA_DE_FIRMA,
  firmante: 'Jorge Palomino Ccori, Dirección',
  firmadoEn: '2026-12-04T15:12:00Z',
  resultado: 'aprobado',
  sha256: ADJUNTO_RESPUESTA.sha256,
  documentoIntegro: true,
  sha256Actual: ADJUNTO_RESPUESTA.sha256,
}

/** El expediente resuelto y firmado, que se queda en el área que preparó la respuesta (FR-302). */
export function expedienteResuelto(cambios: Record<string, unknown> = {}) {
  return expedienteParaAprobacion({
    estado: 'resuelto',
    version: 6,
    movimientos: [
      PRESENTADO,
      ENVIADO_A_APROBACION,
      {
        secuencia: 5,
        accion: 'resuelto',
        creadoEn: FIRMA.firmadoEn,
        actor: FIRMA.firmante,
        estadoAnterior: 'para_aprobacion',
        estadoNuevo: 'resuelto',
      },
    ],
    accionesPermitidas: ['devolver'],
    firma: FIRMA,
    ...cambios,
  })
}

/**
 * A dónde irán los avisos y cuándo surtiría efecto la notificación si se hiciera ahora (enmienda 23, FR-305). Dentro del horario surte
 * efecto el jueves 04/12/2026 a las 11:40 a. m.; fuera del horario, el lunes 07/12/2026 a las 8:00 a. m. Con el canal SMS apagado
 * (el valor por defecto, enmienda 30) la API no anuncia el celular.
 */
export const NOTIFICACION_PREVISTA = {
  correoOculto: 'r•••••@correo.com',
  surteEfectoEn: '2026-12-04T16:40:00Z',
  dentroDelHorario: true,
}

/** La misma vista previa con el canal SMS encendido y un celular verificado. */
export const NOTIFICACION_PREVISTA_CON_SMS = { ...NOTIFICACION_PREVISTA, celularOculto: '9•• ••• 123' }

export const NOTIFICACION_PREVISTA_FUERA_DEL_HORARIO = {
  ...NOTIFICACION_PREVISTA,
  surteEfectoEn: '2026-12-07T13:00:00Z',
  dentroDelHorario: false,
}

/** El expediente resuelto visto por quien puede notificarlo (pantalla 59, T446). */
export function expedienteParaNotificar(cambios: Record<string, unknown> = {}) {
  return expedienteResuelto({
    accionesPermitidas: ['notificar', 'devolver'],
    notificacionPrevista: NOTIFICACION_PREVISTA,
    ...cambios,
  })
}

/**
 * La notificación de la respuesta ya depositada, con su constancia y el estado de cada aviso (FR-305, FR-306). Con el canal SMS
 * apagado (enmienda 30) solo hay aviso por correo.
 */
export const NOTIFICACION = {
  depositadaEn: '2026-12-04T16:42:00Z',
  surteEfectoEn: '2026-12-04T16:42:00Z',
  constanciaId: 'c-notificacion',
  codigoConstancia: 'W9ZD-4HTE-M6QA',
  plazoConfirmacionHasta: '2026-12-11T16:42:00Z',
  avisoCorreo: 'pendiente',
}

/** La misma notificación con el canal SMS encendido y un celular verificado. */
export const NOTIFICACION_CON_SMS = { ...NOTIFICACION, avisoSms: 'pendiente' }

/** El expediente notificado: la respuesta está en la casilla del solicitante. */
export function expedienteNotificado(cambios: Record<string, unknown> = {}) {
  return expedienteResuelto({
    estado: 'notificado',
    version: 7,
    accionesPermitidas: ['archivar'],
    notificacion: NOTIFICACION,
    ...cambios,
  })
}

/** El expediente observado con la subsanación vigente o vencida. */
export function expedienteObservado(vencida: boolean, cambios: Record<string, unknown> = {}) {
  return expedienteDeGestion({
    estado: 'observado',
    version: 2,
    plazoSuspendido: true,
    diasHabilesRestantes: 4,
    movimientos: [
      PRESENTADO,
      {
        secuencia: 2,
        accion: 'observado',
        creadoEn: '2026-12-01T16:20:00Z',
        actor: 'Carmen Soto, Mesa de partes',
        estadoAnterior: 'en_revision',
        estadoNuevo: 'observado',
        comentario: 'La solicitud no tiene firma.',
      },
    ],
    observacion: {
      motivo: 'La solicitud no tiene firma.',
      requisitos: ['Solicitud firmada'],
      subsanarHasta: '2026-12-03T16:20:00Z',
      vencida,
    },
    accionesPermitidas: ['archivar_no_presentado'],
    ...cambios,
  })
}
