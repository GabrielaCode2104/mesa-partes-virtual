/* Piezas comunes de los pasos de la presentación (T255): cabecera con el paso y aviso de solicitud que ya no está disponible. */
import { Link } from 'react-router'
import { Boton } from '../../../componentes'

export function CabeceraDelPaso({ paso, titulo, descripcion }: { paso: number; titulo: string; descripcion?: string }) {
  return (
    <div>
      <p className="text-xs tracking-[0.2em] text-tinta-tenue">{`Paso ${paso} de 4`}</p>
      <h1 className="font-titulo text-2xl leading-snug">{titulo}</h1>
      {descripcion === undefined ? null : <p className="mt-1.5 max-w-prose text-base text-tinta-suave">{descripcion}</p>}
    </div>
  )
}

/** Borrador vencido (24 horas), ajeno, de otra institución o ya presentado: se informa sin detalles. */
export function SolicitudNoDisponible({ destino, rotulo }: { destino: string; rotulo: string }) {
  return (
    <div className="flex flex-col items-center gap-3 rounded-tarjeta border-2 border-dashed border-dorado bg-papel-claro px-4 py-8 text-center">
      <h1 className="font-titulo text-xl font-bold">Esta solicitud ya no está disponible</h1>
      <p className="max-w-prose text-base text-tinta-suave">
        Las solicitudes sin enviar se guardan 24 horas. Si ya la envió, la encontrará en su casilla; si no, empiece de nuevo desde el trámite.
      </p>
      <Boton asChild>
        <Link to={destino}>{rotulo}</Link>
      </Boton>
    </div>
  )
}

export function Cargando({ texto }: { texto: string }) {
  return (
    <p role="status" aria-busy="true" className="py-6 text-base">
      {texto}
    </p>
  )
}
