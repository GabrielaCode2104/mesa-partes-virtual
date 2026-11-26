import { CircleAlert, CircleCheck, Info } from 'lucide-react'
import type { ReactNode } from 'react'
import { cn } from './cn'

export interface PropiedadesDelAviso {
  /**
   * `error` (se anuncia como alerta), `exito` (se anuncia como estado) o `nota` (informativo, no interrumpe). El color
   * acompaña al icono y al texto: nunca es la única señal (WCAG 2.1 AA).
   */
  tono?: 'error' | 'exito' | 'nota'
  className?: string
  children: ReactNode
}

const ESTILOS = {
  error: 'border-lacre bg-aviso-error text-lacre-oscuro',
  exito: 'border-cuero-verde bg-aviso-exito text-exito-oscuro',
  nota: 'border-tinta-tenue bg-papel-viejo text-tinta-sepia',
} as const

const ROLES = { error: 'alert', exito: 'status', nota: 'note' } as const

/** Aviso (RNF-14): mensaje con icono, borde y texto; los errores y los éxitos se anuncian a los lectores de pantalla. */
export function Aviso({ tono = 'nota', className, children }: PropiedadesDelAviso) {
  const Icono = tono === 'error' ? CircleAlert : tono === 'exito' ? CircleCheck : Info
  return (
    <div
      role={ROLES[tono]}
      className={cn('flex gap-3 rounded-tarjeta border-2 px-4 py-3 text-base leading-relaxed', ESTILOS[tono], className)}
    >
      <Icono aria-hidden="true" className="mt-0.5 size-5 shrink-0" />
      <div className="min-w-0 flex-1">{children}</div>
    </div>
  )
}
