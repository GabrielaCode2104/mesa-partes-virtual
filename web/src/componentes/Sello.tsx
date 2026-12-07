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
  // RNF-31 (regla 11, T425): un sello nunca parte su texto en dos líneas, en ninguna pantalla.
  return <span className={cn('sello whitespace-nowrap', tono === 'positivo' ? 'sello-positivo' : 'sello-aviso', className)}>{children}</span>
}
