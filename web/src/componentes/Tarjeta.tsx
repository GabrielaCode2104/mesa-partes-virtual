import { useId, type ReactNode } from 'react'
import { cn } from './cn'

export interface PropiedadesDeLaTarjeta {
  /** Título de la tarjeta; si existe, la tarjeta es una región con nombre. */
  titulo?: string
  className?: string
  children: ReactNode
}

/** Tarjeta (RNF-14): papel viejo con borde de filete. */
export function Tarjeta({ titulo, className, children }: PropiedadesDeLaTarjeta) {
  const idDelTitulo = useId()
  return (
    <section
      aria-labelledby={titulo ? idDelTitulo : undefined}
      className={cn('rounded-tarjeta border border-filete bg-papel-viejo p-4 text-tinta-sepia', className)}
    >
      {titulo ? (
        <h2 id={idDelTitulo} className="mb-2 font-titulo text-lg font-bold">
          {titulo}
        </h2>
      ) : null}
      {children}
    </section>
  )
}
