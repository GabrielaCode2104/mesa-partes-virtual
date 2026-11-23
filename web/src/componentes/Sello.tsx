import type { ReactNode } from 'react'
import { cn } from './cn'

export interface PropiedadesDelSello {
  /** `positivo` (cuero verde) para estados favorables; `aviso` (lacre) para rechazos o avisos. */
  tono?: 'positivo' | 'aviso'
  className?: string
  children: ReactNode
}

/**
 * Sello de estado (RNF-14): insignia circular en mayúsculas. El color comunica el estado, pero el sello siempre lleva
 * texto: nunca se usa el color como única señal (WCAG 2.1 AA).
 */
export function Sello({ tono = 'positivo', className, children }: PropiedadesDelSello) {
  return <span className={cn('sello', tono === 'positivo' ? 'sello-positivo' : 'sello-aviso', className)}>{children}</span>
}
