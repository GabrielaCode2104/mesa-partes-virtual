import { useEffect, useId, useRef, type KeyboardEvent, type ReactNode } from 'react'
import { createPortal } from 'react-dom'

const ENFOCABLES = [
  'a[href]',
  'button:not([disabled])',
  'input:not([disabled])',
  'select:not([disabled])',
  'textarea:not([disabled])',
  '[tabindex]:not([tabindex="-1"])',
].join(',')

export interface PropiedadesDelDialogo {
  /** Título del diálogo; es también su nombre accesible. */
  titulo: string
  /** Se llama al pulsar Escape; el diálogo no se cierra solo, lo cierra quien lo muestra. */
  alCerrar: () => void
  children: ReactNode
}

/**
 * Diálogo modal accesible (RNF-14): al abrirse lleva el foco al primer elemento enfocable, mantiene el foco dentro con
 * Tab y Mayús+Tab, se cierra con Escape y al cerrarse devuelve el foco a quien lo abrió. Se dibuja en el `body`, fuera
 * de la tabla o del formulario que lo abre.
 */
export function Dialogo({ titulo, alCerrar, children }: PropiedadesDelDialogo) {
  const idDelTitulo = useId()
  const panel = useRef<HTMLDivElement>(null)

  useEffect(() => {
    const anterior = document.activeElement instanceof HTMLElement ? document.activeElement : null
    const primero = panel.current?.querySelector<HTMLElement>(ENFOCABLES)
    ;(primero ?? panel.current)?.focus()
    return () => anterior?.focus()
  }, [])

  function alPulsarUnaTecla(evento: KeyboardEvent<HTMLDivElement>) {
    if (evento.key === 'Escape') {
      evento.stopPropagation()
      alCerrar()
      return
    }
    if (evento.key !== 'Tab') {
      return
    }
    const enfocables = Array.from(panel.current?.querySelectorAll<HTMLElement>(ENFOCABLES) ?? [])
    const primero = enfocables[0]
    const ultimo = enfocables[enfocables.length - 1]
    if (primero === undefined || ultimo === undefined) {
      evento.preventDefault()
      return
    }
    if (evento.shiftKey && document.activeElement === primero) {
      evento.preventDefault()
      ultimo.focus()
    } else if (!evento.shiftKey && document.activeElement === ultimo) {
      evento.preventDefault()
      primero.focus()
    }
  }

  return createPortal(
    <div className="fixed inset-0 z-50 flex justify-center overflow-y-auto bg-tinta-sepia/60 p-4">
      <div
        ref={panel}
        role="dialog"
        aria-modal="true"
        aria-labelledby={idDelTitulo}
        tabIndex={-1}
        onKeyDown={alPulsarUnaTecla}
        className="my-auto w-full max-w-lg rounded-tarjeta border border-filete bg-pergamino p-6 text-tinta-sepia shadow-xl focus:outline-none"
      >
        <h2 id={idDelTitulo} className="mb-3 font-titulo text-xl leading-snug">
          {titulo}
        </h2>
        {children}
      </div>
    </div>,
    document.body,
  )
}
