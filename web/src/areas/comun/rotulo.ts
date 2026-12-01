/*
 * Rótulo del catálogo de trámites (T235, FR-274, research R-220). El catálogo es uno solo para todos los tipos de institución;
 * solo cambia el texto: «TUPA» en las públicas y «Tarifario» en las privadas. El tipo viene de `GET /institucion/actual`.
 */
import { useInstitucion } from './ContextoDeInstitucion'

export type RotuloDelCatalogo = 'TUPA' | 'Tarifario'

/** Rótulo según el tipo de la institución; mientras no se conoce, el de las públicas. */
export function rotuloDelCatalogo(tipo: string | undefined): RotuloDelCatalogo {
  return tipo === 'privada' ? 'Tarifario' : 'TUPA'
}

/** Rótulo de la institución del subdominio; debe usarse dentro de `ProveedorDeInstitucion`. */
export function useRotuloDelCatalogo(): RotuloDelCatalogo {
  const institucion = useInstitucion()
  return rotuloDelCatalogo(institucion.estado === 'lista' ? institucion.institucion.tipo : undefined)
}
