/*
 * Avance del seguimiento como línea de tiempo vertical (T377, enmienda 9, FR-286, observación 17): una lista ordenada con un
 * marcador por paso (hecho, en curso o pendiente) y el estado escrito, de modo que el color nunca es la única señal. El marcador y
 * la línea son decoración y se ocultan a los lectores de pantalla. El paso en curso lleva `aria-current="step"`.
 */
import { Check } from 'lucide-react'
import { cn } from '../../../componentes'

export type EstadoDelPaso = 'hecho' | 'actual' | 'pendiente'

export interface PasoDeLaLinea {
  nombre?: string | undefined
  estado?: EstadoDelPaso | undefined
}

const TEXTO_DEL_ESTADO: Readonly<Record<EstadoDelPaso, string>> = { hecho: 'Hecho', actual: 'En curso', pendiente: 'Pendiente' }

const ESTILO_DEL_MARCADOR: Readonly<Record<EstadoDelPaso, string>> = {
  hecho: 'border-cuero-verde bg-cuero-verde text-papel-claro',
  actual: 'border-tinta-sepia bg-papel-claro text-tinta-sepia',
  pendiente: 'border-borde-campo bg-papel-claro text-tinta-tenue',
}

export function LineaDeTiempo({ pasos }: { pasos: readonly PasoDeLaLinea[] }) {
  return (
    <ol aria-label="Avance del trámite" className="flex flex-col">
      {pasos.map((paso, indice) => {
        const estado = paso.estado ?? 'pendiente'
        const esElUltimo = indice === pasos.length - 1
        return (
          <li key={paso.nombre ?? indice} aria-current={estado === 'actual' ? 'step' : undefined} className="flex gap-3">
            <div aria-hidden="true" className="flex flex-col items-center">
              <span data-marcador={estado} className={cn('flex size-7 shrink-0 items-center justify-center rounded-full border-2', ESTILO_DEL_MARCADOR[estado])}>
                {estado === 'hecho' ? <Check className="size-4" strokeWidth={3} /> : estado === 'actual' ? <span className="size-3 rounded-full bg-tinta-sepia" /> : null}
              </span>
              {esElUltimo ? null : <span data-conector="" className={cn('min-h-6 w-0.5 flex-1', estado === 'hecho' ? 'bg-cuero-verde' : 'bg-borde-campo')} />}
            </div>
            <div className={cn('flex flex-col pt-0.5', esElUltimo ? '' : 'pb-4')}>
              <span className={cn('text-base', estado === 'actual' ? 'font-semibold text-tinta-sepia' : estado === 'hecho' ? 'text-tinta-sepia' : 'text-tinta-tenue')}>
                {paso.nombre ?? ''}
              </span>
              <span className={cn('text-sm', estado === 'hecho' ? 'text-cuero-verde' : 'text-tinta-tenue')}>{TEXTO_DEL_ESTADO[estado]}</span>
            </div>
          </li>
        )
      })}
    </ol>
  )
}
