import { useSyncExternalStore } from 'react'

/** Ancho desde el cual el administrado deja la columna de celular y usa el escritorio (T382, RNF-30). */
export const CONSULTA_DE_ESCRITORIO = '(min-width:1024px)'

function suscribirse(avisar: () => void): () => void {
  if (typeof window.matchMedia !== 'function') {
    return () => undefined
  }
  const consulta = window.matchMedia(CONSULTA_DE_ESCRITORIO)
  consulta.addEventListener('change', avisar)
  return () => consulta.removeEventListener('change', avisar)
}

const instantanea = () => typeof window.matchMedia === 'function' && window.matchMedia(CONSULTA_DE_ESCRITORIO).matches

/**
 * Verdadero desde 1024 px de ancho. Se lee de la ventana y no de las clases del CSS porque el diseño decide qué navegación dibuja
 * (la del encabezado o la inferior) y no puede haber las dos a la vez. Sin `matchMedia` se ve como celular.
 */
export function useEsEscritorio(): boolean {
  return useSyncExternalStore(suscribirse, instantanea, () => false)
}
