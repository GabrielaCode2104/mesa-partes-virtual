import type { ReactNode } from 'react'
import { cn } from './cn'

export interface PropiedadesDelEstadoVacio {
  titulo: string
  descripcion?: string
  /** Icono decorativo; el significado lo da el título. */
  icono?: ReactNode
  /** Acción sugerida (por ejemplo, un botón). */
  accion?: ReactNode
  className?: string
}

/** Estado vacío (RNF-14): explica por qué no hay contenido y qué se puede hacer. */
export function EstadoVacio({ titulo, descripcion, icono, accion, className }: PropiedadesDelEstadoVacio) {
  return (
    <div className={cn('flex flex-col items-center gap-2 px-4 py-8 text-center text-tinta-sepia', className)}>
      {icono ? <div aria-hidden="true">{icono}</div> : null}
      <p className="font-titulo text-lg font-bold">{titulo}</p>
      {descripcion ? <p className="max-w-prose text-base text-tinta-suave">{descripcion}</p> : null}
      {accion ? <div className="mt-2">{accion}</div> : null}
    </div>
  )
}
