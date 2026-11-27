import type { ReactNode } from 'react'
import { cn } from './cn'

export interface PropiedadesDelEncabezado {
  nombre: string
  /** Dirección del logotipo; si falta se muestra solo el nombre. */
  logotipoUrl?: string | undefined
  /** Acciones al final del encabezado (por ejemplo, «Cerrar sesión» en los diseños con sesión, FR-018). */
  acciones?: ReactNode
  className?: string
}

/**
 * Encabezado institucional (RNF-14): logotipo y nombre de la institución con el acento institucional
 * (`--color-institucion`, que el contexto de institución de T070 reemplaza en tiempo de ejecución).
 */
export function EncabezadoInstitucional({ nombre, logotipoUrl, acciones, className }: PropiedadesDelEncabezado) {
  return (
    <header className={cn('flex items-center gap-3 border-b-4 border-institucion bg-pergamino px-4 py-3', className)}>
      {logotipoUrl ? (
        <img src={logotipoUrl} alt={`Logotipo de ${nombre}`} className="h-12 w-12 object-contain" />
      ) : null}
      <p className="font-titulo text-lg font-bold text-tinta-sepia">{nombre}</p>
      {acciones !== undefined ? <div className="ml-auto">{acciones}</div> : null}
    </header>
  )
}
