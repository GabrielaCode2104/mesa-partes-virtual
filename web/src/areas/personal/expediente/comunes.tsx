/*
 * Piezas comunes de las pantallas del expediente del personal (T292, pantallas 55 a 57): estados de carga y de error, la
 * explicación de un expediente que ya no admite la acción, el error de una acción con su «Actualizar» y las etiquetas de lectura.
 */
import { Link } from 'react-router'
import { RUTA_BASE_DE_LA_API } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import type { ExpedienteDeGestion } from '../../../api/gestion'
import { Aviso, Boton } from '../../../componentes'
import { RUTAS, rutaDelExpedienteDeGestion } from '../../../rutas/areas'
import { ErrorDeCarga, mensajeDe, SinSesion } from '../../institucion/comunes'

const ESTADOS: Record<string, string> = {
  pendiente_pago: 'Pendiente de pago',
  en_revision: 'En revisión',
  observado: 'Observado',
  derivado: 'Derivado',
  en_atencion: 'En atención',
  para_aprobacion: 'Para aprobación y firma',
  resuelto: 'Resuelto',
  notificado: 'Notificado',
  archivado: 'Archivado',
}

/** El estado del expediente como lo lee el personal, que distingue derivado, en atención y para aprobación. */
export function textoDelEstadoDeGestion(estado: string): string {
  return ESTADOS[estado] ?? estado.replaceAll('_', ' ')
}

const ACCIONES_DE_LA_RUTA: Record<string, string> = {
  revisar_requisitos: 'Revisar requisitos',
  revisar_visto_bueno: 'Revisar y dar visto bueno',
  aprobar_firmar: 'Aprobar y firmar',
}

/** La acción de un paso de la ruta sugerida. */
export function textoDeLaAccionDeLaRuta(accion: string): string {
  return ACCIONES_DE_LA_RUTA[accion] ?? accion.replaceAll('_', ' ')
}

const MOVIMIENTOS: Record<string, string> = {
  presentado: 'Presentado',
  derivado: 'Derivado',
  observado: 'Observado',
  subsanado: 'Subsanado',
  tomado: 'Tomado',
  devuelto: 'Devuelto',
  enviado_a_aprobacion: 'Enviado a aprobación',
  // T500 (FR-326): el movimiento de la decisión del director se llama «Firmado» en la hoja de ruta.
  resuelto: 'Firmado',
  visto_bueno_dado: 'Visto bueno dado',
  notificado: 'Notificado',
  archivado: 'Archivado',
}

/** El nombre de un movimiento de la hoja de ruta; uno que no se conoce se muestra legible. */
export function textoDelMovimiento(accion: string): string {
  const conocido = MOVIMIENTOS[accion]
  if (conocido !== undefined) {
    return conocido
  }
  const legible = accion.replaceAll('_', ' ')
  return legible.charAt(0).toUpperCase() + legible.slice(1)
}

/**
 * Dirección para ver el contenido de un documento del expediente. Es la ruta del personal (T485, FR-308, FR-310), que decide el
 * acceso por el expediente; la del administrado es solo del solicitante y no se usa en estas pantallas.
 */
export function enlaceDelDocumento(expedienteId: string, documentoId: string): string {
  return `${RUTA_BASE_DE_LA_API}/gestion/expedientes/${encodeURIComponent(expedienteId)}/documentos/${encodeURIComponent(documentoId)}/contenido`
}

export function Cargando({ texto = 'Cargando el expediente…' }: { texto?: string }) {
  return (
    <p role="status" aria-busy="true" className="py-6 text-base">
      {texto}
    </p>
  )
}

/**
 * Lo que se ve cuando el expediente no se puede abrir: uno propio (FR-243) o inexistente se explican sin dar ningún dato y con el
 * camino de vuelta, y cualquier otro fallo ofrece reintentar. Sin sesión se lleva a iniciar sesión.
 */
export function ErrorDelExpediente({ error, alReintentar }: { error: unknown; alReintentar: () => void }) {
  const volver = (
    <Link to={RUTAS.institucion.bandeja} className="inline-block min-h-11 py-2.5 text-base underline">
      Volver a la bandeja
    </Link>
  )
  if (error instanceof ErrorDeApi && error.codigo === 'expediente_propio') {
    return (
      <div className="flex flex-col gap-3">
        <h1 className="font-titulo text-2xl leading-snug">No puede gestionar este expediente</h1>
        <p className="text-base">{mensajeDe(error)}</p>
        {volver}
      </div>
    )
  }
  if (error instanceof ErrorDeApi && error.estado === 404) {
    return (
      <div className="flex flex-col gap-3">
        <h1 className="font-titulo text-2xl leading-snug">No encontramos este expediente</h1>
        <p className="text-base">Puede que ya no exista o que no sea de su institución.</p>
        {volver}
      </div>
    )
  }
  return (
    <>
      <SinSesion error={error} />
      <ErrorDeCarga error={error} alReintentar={alReintentar} />
    </>
  )
}

/** Un expediente que ya no está en revisión (otra persona lo derivó u observó): no admite verificar ni observar. */
export function YaNoEstaEnRevision({ expedienteId }: { expedienteId: string }) {
  return (
    <div className="flex flex-col gap-3">
      <h1 className="font-titulo text-2xl leading-snug">Este expediente ya no está en revisión</h1>
      <p className="text-base">Otra persona lo atendió mientras usted lo revisaba. Abra el expediente para ver su estado actual.</p>
      <Link to={rutaDelExpedienteDeGestion(expedienteId)} className="inline-block min-h-11 py-2.5 text-base underline">
        Ver el expediente
      </Link>
    </div>
  )
}

/** Códigos que significan que el expediente cambió y hay que volver a leerlo antes de intentarlo otra vez. */
const CODIGOS_QUE_PIDEN_ACTUALIZAR = new Set(['conflicto_de_estado', 'transicion_no_permitida'])

/** El error de una acción, con el foco, y «Actualizar» cuando el expediente cambió (FR-238). */
export function ErrorDeLaAccion({ error, alActualizar }: { error: unknown; alActualizar: () => void }) {
  const cambio = error instanceof ErrorDeApi && CODIGOS_QUE_PIDEN_ACTUALIZAR.has(error.codigo)
  return (
    <Aviso tono="error">
      <p>{mensajeDe(error)}</p>
      {cambio ? (
        <Boton variante="secundario" className="mt-3" onClick={alActualizar}>
          Actualizar
        </Boton>
      ) : null}
    </Aviso>
  )
}

/** Número y trámite del expediente, bajo el título de las pantallas de verificar y observar. */
export function ResumenDelExpediente({ expediente }: { expediente: ExpedienteDeGestion }) {
  return (
    <div>
      <p className="text-base font-semibold">{`Expediente ${expediente.numero}`}</p>
      {expediente.tramite === undefined ? null : <p className="text-base text-tinta-suave">{expediente.tramite}</p>}
    </div>
  )
}
