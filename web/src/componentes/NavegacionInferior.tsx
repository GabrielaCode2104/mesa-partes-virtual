import type { ReactNode } from 'react'
import { NavLink } from 'react-router'
import { cn } from './cn'

export interface ElementoDeNavegacion {
  etiqueta: string
  ruta: string
  icono?: ReactNode
  /** Si también se marca en las rutas que cuelgan de la suya (por ejemplo, el detalle de un trámite). Por defecto, solo la exacta. */
  incluyeSubrutas?: boolean
}

/**
 * Navegación inferior del celular (RNF-14). Cada elemento lleva texto además del icono y el elemento activo se marca con
 * `aria-current="page"` (lo agrega `NavLink`). Los módulos posteriores agregan sus pestañas; en el módulo 1 no se
 * muestran las que todavía no existen (por ejemplo «Trámites»).
 */
export function NavegacionInferior({
  elementos,
  enEncabezado = false,
}: {
  elementos: readonly ElementoDeNavegacion[]
  /** En el escritorio (T382, RNF-30) la misma navegación va en el encabezado, en una fila y sin la franja de abajo. */
  enEncabezado?: boolean
}) {
  return (
    <nav aria-label="Navegación principal" className={enEncabezado ? undefined : 'border-t border-filete bg-papel-viejo'}>
      <ul className={enEncabezado ? 'flex gap-2' : 'flex'}>
        {elementos.map((elemento) => (
          <li key={elemento.ruta} className={enEncabezado ? undefined : 'flex-1'}>
            <NavLink
              to={elemento.ruta}
              end={elemento.incluyeSubrutas !== true}
              className={({ isActive }) =>
                cn(
                  enEncabezado
                    ? 'flex min-h-11 items-center px-3 py-2 font-texto text-base'
                    : 'flex min-h-14 flex-col items-center justify-center gap-0.5 px-2 py-1 font-texto text-sm',
                  isActive ? 'font-bold text-lacre' : 'text-tinta-sepia',
                  enEncabezado && isActive && 'underline decoration-2 underline-offset-8',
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
