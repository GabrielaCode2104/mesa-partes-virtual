import type { ReactNode } from 'react'

export interface PropiedadesDeDosColumnas {
  izquierda: ReactNode
  derecha: ReactNode
}

/**
 * Dos columnas del escritorio del administrado (T382, RNF-30, observación 9): en el celular y la tableta se apilan, primero la
 * izquierda; desde 1024 px van lado a lado, alineadas arriba, dentro del ancho máximo de 72 rem que da el diseño. La izquierda lleva
 * los datos (el detalle, el resumen, el expediente) y la derecha lo que la persona hace (requisitos, declaración, pago, avance).
 */
export function DosColumnas({ izquierda, derecha }: PropiedadesDeDosColumnas) {
  return (
    <div className="flex flex-col gap-4 lg:grid lg:grid-cols-2 lg:items-start lg:gap-8">
      <div data-columna="izquierda" className="flex min-w-0 flex-col gap-4">
        {izquierda}
      </div>
      <div data-columna="derecha" className="flex min-w-0 flex-col gap-4">
        {derecha}
      </div>
    </div>
  )
}
