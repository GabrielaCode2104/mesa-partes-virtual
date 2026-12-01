import type { ReactNode } from 'react'
import { NavLink } from 'react-router'
import { cn } from './cn'

export interface ElementoDeNavegacion {
  etiqueta: string
  ruta: string
  icono?: ReactNode
}

/**
 * Navegación inferior del celular (RNF-14). Cada elemento lleva texto además del icono y el elemento activo se marca con
 * `aria-current="page"` (lo agrega `NavLink`). Los módulos posteriores agregan sus pestañas; en el módulo 1 no se
 * muestran las que todavía no existen (por ejemplo «Trámites»).
 */
export function NavegacionInferior({ elementos }: { elementos: readonly ElementoDeNavegacion[] }) {
  return (
    <nav aria-label="Navegación principal" className="border-t border-filete bg-papel-viejo">
      <ul className="flex">
        {elementos.map((elemento) => (
          <li key={elemento.ruta} className="flex-1">
            <NavLink
              to={elemento.ruta}
              end
              className={({ isActive }) =>
                cn(
                  'flex min-h-14 flex-col items-center justify-center gap-0.5 px-2 py-1 font-texto text-sm',
                  isActive ? 'font-bold text-lacre' : 'text-tinta-sepia',
                )
              }
            >
              {elemento.icono}
              <span>{elemento.etiqueta}</span>
            </NavLink>
          </li>
        ))}
      </ul>
    </nav>
  )
}
