import { acortarNombreDeArchivo } from '../api/nombreDeArchivo'

export interface PropiedadesDelNombreDeArchivo {
  nombre: string
  className?: string
}

/**
 * Nombre de un archivo (T375, RNF-29 d): un nombre largo se ve acortado en el medio y con la extensión. El nombre completo queda en
 * el título (al pasar el puntero) y en un texto para lectores de pantalla; el texto acortado se oculta a ellos para no leerlo dos
 * veces. Un nombre corto se muestra tal cual.
 */
export function NombreDeArchivo({ nombre, className }: PropiedadesDelNombreDeArchivo) {
  const corto = acortarNombreDeArchivo(nombre)
  if (corto === nombre) {
    return <span className={className}>{nombre}</span>
  }
  return (
    <span title={nombre} className={className}>
      <span aria-hidden="true">{corto}</span>
      <span className="sr-only">{nombre}</span>
    </span>
  )
}
