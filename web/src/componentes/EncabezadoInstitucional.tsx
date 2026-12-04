import type { ReactNode } from 'react'
import { cn } from './cn'

export interface PropiedadesDelEncabezado {
  nombre: string
  /** Dirección del logotipo; si falta se muestra solo el nombre. */
  logotipoUrl?: string | undefined
  /** Acciones al final del encabezado (por ejemplo, «Cerrar sesión» en los diseños con sesión, FR-018). */
  acciones?: ReactNode
  /** Navegación en el encabezado, entre el nombre y las acciones (escritorio del administrado, T382, RNF-30). */
  navegacion?: ReactNode
  className?: string
}

/**
 * Encabezado institucional (RNF-14, RNF-17): logotipo y nombre de la institución con el acento institucional
 * (`--color-institucion`, que el contexto de institución de T070 reemplaza en tiempo de ejecución). Con cualquier nombre se
 * mantiene ordenado (versión 25 del lienzo): el logotipo tiene tamaño fijo; el nombre ocupa como máximo dos líneas y, si no
 * cabe, se recorta con puntos suspensivos conservando el nombre completo en `title` y en el texto; las acciones no se encogen ni
 * se parten; y todo se alinea al centro vertical.
 */
export function EncabezadoInstitucional({ nombre, logotipoUrl, acciones, navegacion, className }: PropiedadesDelEncabezado) {
  return (
    <header className={cn('flex items-center gap-3 border-b-4 border-institucion bg-pergamino px-4 py-3', className)}>
      {logotipoUrl ? (
        <img src={logotipoUrl} alt={`Logotipo de ${nombre}`} className="size-12 shrink-0 object-contain" />
      ) : null}
      <p title={nombre} className="line-clamp-2 min-w-0 flex-1 break-words font-titulo text-lg font-bold leading-snug text-tinta-sepia">
        {nombre}
      </p>
      {navegacion !== undefined ? <div className="shrink-0">{navegacion}</div> : null}
      {acciones !== undefined ? <div className="shrink-0 whitespace-nowrap">{acciones}</div> : null}
    </header>
  )
}
