/*
 * Enlace de regreso a la pantalla principal de un área (T521, FR-335). Es navegación, así que es un enlace y no un botón (RNF-32).
 */
import { ChevronLeft } from 'lucide-react'
import { Link } from 'react-router'

export interface PropiedadesDelEnlaceDeRegreso {
  /** Pantalla principal a la que vuelve. */
  a: string
  /** Texto del enlace, por ejemplo «Volver al panel» o «Volver a la bandeja». */
  children: string
}

export function EnlaceDeRegreso({ a, children }: PropiedadesDelEnlaceDeRegreso) {
  return (
    <Link
      to={a}
      className="mb-3 inline-flex min-h-11 w-fit items-center gap-1 text-base text-lacre no-underline hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
    >
      <ChevronLeft aria-hidden="true" className="size-5 shrink-0" />
      {children}
    </Link>
  )
}
