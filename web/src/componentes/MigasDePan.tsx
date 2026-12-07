import { Fragment } from 'react'
import { Link } from 'react-router'

export interface ElementoDeMigas {
  etiqueta: string
  /** Ruta del enlace; el último elemento (la página actual) no lleva. */
  ruta?: string
}

/**
 * Migas de pan del escritorio (RNF-31, regla 7): la jerarquía de la pantalla, con enlaces y la página actual marcada. Solo se
 * ven desde 1024 px; en el celular la navegación es la barra inferior.
 */
export function MigasDePan({ elementos }: { elementos: readonly ElementoDeMigas[] }) {
  return (
    <nav aria-label="Ruta de navegación" className="hidden text-sm text-tinta-sepia/80 lg:block">
      {elementos.map((elemento, indice) => (
        <Fragment key={`${elemento.etiqueta}-${indice}`}>
          {indice > 0 ? <span aria-hidden="true"> / </span> : null}
          {elemento.ruta !== undefined && indice < elementos.length - 1 ? (
            <Link to={elemento.ruta} className="text-lacre underline">
              {elemento.etiqueta}
            </Link>
          ) : (
            <span aria-current="page">{elemento.etiqueta}</span>
          )}
        </Fragment>
      ))}
    </nav>
  )
}
