import { CircleAlert, CircleCheck, Info } from 'lucide-react'
import { useEffect, useRef, type ReactNode } from 'react'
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
  // Solo el error recibe el foco. Se ve con un solo borde discreto del color del recuadro, pegado a su borde y sin separación, para
  // que no parezca un borde doble (T378, observación 19).
  error: 'border-lacre bg-aviso-error text-lacre-oscuro focus-visible:outline-1 focus-visible:outline-offset-0 focus-visible:outline-lacre',
  exito: 'border-cuero-verde bg-aviso-exito text-exito-oscuro',
  nota: 'border-tinta-tenue bg-papel-viejo text-tinta-sepia',
} as const

const ROLES = { error: 'alert', exito: 'status', nota: 'note' } as const

/**
 * Aviso (RNF-14): mensaje con icono, borde y texto; los errores y los éxitos se anuncian a los lectores de pantalla.
 * Un error, al aparecer, hace que la pantalla se desplace hasta él y le mueve el foco (RNF-16, T153): quien usa teclado o
 * lector de pantalla lo percibe aunque el formulario sea largo y el mensaje quede fuera de la vista.
 */
export function Aviso({ tono = 'nota', className, children }: PropiedadesDelAviso) {
  const Icono = tono === 'error' ? CircleAlert : tono === 'exito' ? CircleCheck : Info
  const referencia = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (tono !== 'error' || referencia.current === null) {
      return
    }
    // `scrollIntoView` puede no existir (entornos sin diseño): el foco, que es lo esencial, se mueve igual.
    referencia.current.scrollIntoView?.({ block: 'center' })
    referencia.current.focus({ preventScroll: true })
  }, [tono])

  return (
    <div
      ref={referencia}
      tabIndex={tono === 'error' ? -1 : undefined}
      role={ROLES[tono]}
      className={cn(
        'flex gap-3 rounded-tarjeta border-2 px-4 py-3 text-base leading-relaxed',
        ESTILOS[tono],
        className,
      )}
    >
      <Icono aria-hidden="true" className="mt-0.5 size-5 shrink-0" />
      <div className="min-w-0 flex-1">{children}</div>
    </div>
  )
}
