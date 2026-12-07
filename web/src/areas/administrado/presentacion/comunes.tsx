/*
 * Piezas comunes de los pasos de la presentación (T255): cabecera con el paso, aviso de solicitud que ya no está disponible y
 * aviso de trámite ya presentado al volver atrás después de enviar (T371, FR-285).
 */
import { useQuery } from '@tanstack/react-query'
import { Check } from 'lucide-react'
import type { ReactElement, ReactNode } from 'react'
import { Link } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { AnchoDePantalla, Boton, cn, MigasDePan } from '../../../componentes'
import { RUTAS, rutaDelExpediente, rutaDelTramite } from '../../../rutas/areas'
import { formatearCosto } from '../tramites/formatos'

export function CabeceraDelPaso({
  paso,
  titulo,
  descripcion,
  tramite,
}: {
  paso: number
  titulo: string
  descripcion?: string
  /** Trámite que se presenta; se desconoce mientras carga. Con él se muestra la línea «Trámite X · costo» debajo del título (T424). */
  tramite?: { nombre: string; costo: string } | undefined
}) {
  return (
    <div>
      {/* En escritorio el indicador numerado de pasos (T415) reemplaza a este rótulo. */}
      <p className="text-xs tracking-[0.2em] text-tinta-tenue lg:hidden">{`Paso ${paso} de 4`}</p>
      <h1 className="font-titulo text-2xl leading-snug lg:font-normal">{titulo}</h1>
      {descripcion === undefined ? null : <p className="mt-1.5 max-w-prose text-base text-tinta-suave">{descripcion}</p>}
      {tramite === undefined ? null : (
        <p className="mt-3 text-[0.9375rem]">
          Trámite <strong>{tramite.nombre}</strong> · {formatearCosto(tramite.costo)}
        </p>
      )}
    </div>
  )
}

/** Nombre de quien presenta, de la sesión que ya existe (`GET /auth/sesion`); nulo mientras carga o si no se pudo leer (T424). */
export function useNombreDelSolicitante(cliente: typeof clienteDeApi): string | undefined {
  const sesion = useQuery({ queryKey: ['sesion'], queryFn: () => resolver(cliente.GET('/auth/sesion')), retry: false })
  const nombres = sesion.data?.nombres
  return nombres === undefined || nombres === '' ? undefined : nombres
}

const PASOS = ['Trámite', 'Para quién', 'Documentos', 'Enviar'] as const

/**
 * Indicador numerado de pasos del asistente (RNF-31, regla 3): los pasos hechos llevan una marca, el actual su número y
 * `aria-current="step"`, y los pendientes su número. Solo se ve desde 1024 px; en el celular queda el rótulo «Paso N de 4».
 */
export function PasosDeLaPresentacion({ actual }: { actual: 2 | 3 | 4 }) {
  return (
    <ol aria-label="Pasos para presentar el trámite" className="m-0 hidden list-none items-center p-0 lg:flex">
      {PASOS.map((nombre, indice) => {
        const numero = indice + 1
        const estado = numero < actual ? 'hecho' : numero === actual ? 'actual' : 'pendiente'
        return (
          <li
            key={nombre}
            data-estado={estado}
            aria-current={estado === 'actual' ? 'step' : undefined}
            className={cn('flex items-center gap-2.5', numero > 1 && 'flex-1 before:mx-3 before:h-0.5 before:min-w-6 before:flex-1', estado === 'pendiente' ? 'before:bg-filete' : 'before:bg-lacre')}
          >
            <span
              className={cn(
                'flex size-[1.875rem] shrink-0 items-center justify-center rounded-full border-[1.5px] text-[0.9375rem] font-semibold',
                estado === 'pendiente' ? 'border-borde-campo bg-transparent text-tinta-suave' : 'border-lacre bg-lacre text-papel-claro',
              )}
            >
              {estado === 'hecho' ? <Check aria-hidden="true" className="size-4" strokeWidth={3} /> : numero > 1 ? numero : null}
            </span>
            <span className={cn('text-[0.9375rem]', estado === 'actual' ? 'font-semibold' : 'text-tinta-suave')}>{nombre}</span>
          </li>
        )
      })}
    </ol>
  )
}

/**
 * Marco de los pasos 2, 3 y 4 de la presentación (T415, RNF-31, lienzo versión 41): columna centrada de 45 rem, migas de pan hasta
 * «Presentar», el indicador de pasos, el trámite con su costo y el contenido del paso dentro de una tarjeta. En el celular solo
 * apila el contenido.
 */
export function AsistenteDePresentacion({
  paso,
  tramiteId,
  tramite,
  children,
}: {
  paso: 2 | 3 | 4
  tramiteId: string
  /** Se desconoce mientras carga o si la consulta falla; entonces las migas dicen «Trámite». */
  tramite: { nombre: string } | undefined
  children: ReactNode
}) {
  return (
    <AnchoDePantalla ancho="asistente" className="flex flex-col gap-4 py-4 lg:gap-5 lg:py-0">
      <MigasDePan
        elementos={[
          { etiqueta: 'Inicio', ruta: RUTAS.administrado.portada },
          { etiqueta: 'Trámites', ruta: RUTAS.administrado.tramites },
          { etiqueta: tramite?.nombre ?? 'Trámite', ruta: rutaDelTramite(tramiteId) },
          { etiqueta: 'Presentar' },
        ]}
      />
      <div className="flex flex-col gap-4 lg:gap-5 lg:rounded-tarjeta lg:border lg:border-filete lg:bg-pergamino lg:px-9 lg:py-8">
        <PasosDeLaPresentacion actual={paso} />
        {children}
      </div>
    </AnchoDePantalla>
  )
}

/** Pie de cada paso (RNF-31, reglas 1 y 8): «Volver» como botón secundario y la acción principal, separados por un filete. */
export function PieDelPaso({ volverA, children }: { volverA: string; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-3 lg:flex-row lg:items-center lg:justify-between lg:border-t lg:border-filete lg:pt-5">
      <Boton asChild variante="secundario" className="hidden lg:inline-flex">
        <Link to={volverA}>Volver</Link>
      </Boton>
      {children}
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
