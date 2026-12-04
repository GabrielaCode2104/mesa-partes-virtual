/*
 * Piezas comunes de los pasos de la presentación (T255): cabecera con el paso, aviso de solicitud que ya no está disponible y
 * aviso de trámite ya presentado al volver atrás después de enviar (T371, FR-285).
 */
import type { ReactElement } from 'react'
import { Link } from 'react-router'
import { ErrorDeApi } from '../../../api/errores'
import { Boton } from '../../../componentes'
import { rutaDelExpediente } from '../../../rutas/areas'

export function CabeceraDelPaso({ paso, titulo, descripcion }: { paso: number; titulo: string; descripcion?: string }) {
  return (
    <div>
      <p className="text-xs tracking-[0.2em] text-tinta-tenue">{`Paso ${paso} de 4`}</p>
      <h1 className="font-titulo text-2xl leading-snug">{titulo}</h1>
      {descripcion === undefined ? null : <p className="mt-1.5 max-w-prose text-base text-tinta-suave">{descripcion}</p>}
    </div>
  )
}

/** Borrador vencido (24 horas), ajeno o de otra institución: se informa sin detalles. */
export function SolicitudNoDisponible({ destino, rotulo }: { destino: string; rotulo: string }) {
  return (
    <div className="flex flex-col items-center gap-3 rounded-tarjeta border-2 border-dashed border-dorado bg-papel-claro px-4 py-8 text-center">
      <h1 className="font-titulo text-xl font-bold">Esta solicitud ya no está disponible</h1>
      <p className="max-w-prose text-base text-tinta-suave">
        Las solicitudes sin enviar se guardan 24 horas. Si ya la envió, la encontrará en su casilla. Si no la envió, empiece de nuevo desde el trámite.
      </p>
      <Boton asChild>
        <Link to={destino}>{rotulo}</Link>
      </Boton>
    </div>
  )
}

/** Volver atrás después de enviar (T371, FR-285): el borrador ya se presentó y se ofrece el seguimiento de su expediente. */
export function TramiteYaPresentado({ expedienteId, numero }: { expedienteId: string; numero: string }) {
  return (
    <div className="flex flex-col items-center gap-3 rounded-tarjeta border-2 border-dashed border-dorado bg-papel-claro px-4 py-8 text-center">
      <h1 className="font-titulo text-xl font-bold">Este trámite ya fue presentado</h1>
      <p className="max-w-prose text-base text-tinta-suave">{`Expediente ${numero}. Puede ver cómo avanza en su seguimiento.`}</p>
      <Boton asChild>
        <Link to={rutaDelExpediente(expedienteId)}>Ver el seguimiento</Link>
      </Boton>
    </div>
  )
}

/**
 * Aviso cuando no se puede leer el borrador: «ya fue presentado» si la API responde `borrador_ya_enviado` con su expediente
 * (T371, FR-285), «ya no está disponible» si responde 404. Devuelve nulo para cualquier otro error.
 */
export function avisoDeBorrador(error: unknown, destino: string, rotulo: string): ReactElement | null {
  if (!(error instanceof ErrorDeApi)) {
    return null
  }
  const { expedienteId, numero } = error.extensiones
  if (error.codigo === 'borrador_ya_enviado' && typeof expedienteId === 'string' && typeof numero === 'string') {
    return <TramiteYaPresentado expedienteId={expedienteId} numero={numero} />
  }
  return error.estado === 404 ? <SolicitudNoDisponible destino={destino} rotulo={rotulo} /> : null
}

export function Cargando({ texto }: { texto: string }) {
  return (
    <p role="status" aria-busy="true" className="py-6 text-base">
      {texto}
    </p>
  )
}
