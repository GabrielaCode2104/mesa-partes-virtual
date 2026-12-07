import type { ReactNode } from 'react'
import { cn } from './cn'

/**
 * Anchos de contenido de las pantallas de escritorio (RNF-31, lienzo versión 41). Todos quedan por debajo del tope de 72 rem de
 * RNF-30. Las clases se escriben completas para que Tailwind las encuentre.
 */
const ANCHOS = {
  /** Formulario corto en tarjeta angosta, como el ingreso (28 rem). */
  tarjeta: 'lg:max-w-[28rem]',
  /** Tarjeta de segundo factor e invitación (35 rem). */
  formulario: 'lg:max-w-[35rem]',
  /** Asistentes, trámite presentado, resultado del pago y constancia (45 rem). */
  asistente: 'lg:max-w-[45rem]',
  /** Casilla (50 rem). */
  casilla: 'lg:max-w-[50rem]',
  /** Catálogo y detalle del trámite (65 rem). */
  catalogo: 'lg:max-w-[65rem]',
} as const

export type AnchoDeLaPantalla = keyof typeof ANCHOS

export interface PropiedadesDelAnchoDePantalla {
  ancho: AnchoDeLaPantalla
  className?: string
  children: ReactNode
}

/** Da a la pantalla un solo ancho de contenido, centrado, desde 1024 px (RNF-31, regla 4). En el celular ocupa todo el ancho. */
export function AnchoDePantalla({ ancho, className, children }: PropiedadesDelAnchoDePantalla) {
  return (
    <div data-ancho={ancho} className={cn('mx-auto w-full', ANCHOS[ancho], className)}>
      {children}
    </div>
  )
}
