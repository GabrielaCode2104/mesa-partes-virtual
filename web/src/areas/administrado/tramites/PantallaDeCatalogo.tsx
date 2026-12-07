/*
 * Pantalla 37: catálogo público de trámites (T232, FR-205, FR-274). No necesita sesión: muestra los trámites activos de la
 * institución con su costo, plazo y área. El rótulo es «TUPA» en las instituciones públicas y «Tarifario» en las privadas.
 */
import { Link } from 'react-router'
import { clienteDeApi } from '../../../api/cliente'
import { useTramitesPublicos } from '../../../api/tramites'
import { AnchoDePantalla, EstadoVacio, MigasDePan, Tarjeta } from '../../../componentes'
import { RUTAS, rutaDelTramite } from '../../../rutas/areas'
import type { RotuloDelCatalogo } from '../../comun/rotulo'
import { ErrorDeCarga } from '../../institucion/comunes'
import { formatearCosto, formatearPlazo } from './formatos'

export interface PropiedadesDelCatalogo {
  cliente?: typeof clienteDeApi
  rotulo: RotuloDelCatalogo
}

export function PantallaDeCatalogo({ cliente = clienteDeApi, rotulo }: PropiedadesDelCatalogo) {
  const lista = useTramitesPublicos(cliente)

  return (
    // T413 (RNF-31, lienzo versión 41): migas de pan, un solo ancho de 65 rem y cuadrícula de 3 columnas en escritorio.
    <AnchoDePantalla ancho="catalogo" className="flex flex-col gap-4 py-4 lg:gap-6 lg:py-0">
      <MigasDePan elementos={[{ etiqueta: 'Inicio', ruta: RUTAS.administrado.portada }, { etiqueta: 'Trámites' }]} />
      <div>
        <h1 className="font-titulo text-2xl leading-snug lg:text-[1.625rem] lg:font-normal">Trámites · {rotulo}</h1>
        <p className="mt-1.5 text-base text-tinta-suave">Estos son los trámites que atiende la institución, con su costo y plazo.</p>
      </div>
      {lista.isPending ? (
        <p role="status" aria-busy="true" className="py-6 text-base">
          Cargando los trámites…
        </p>
      ) : lista.isError ? (
        <ErrorDeCarga error={lista.error} alReintentar={() => void lista.refetch()} />
      ) : lista.data.length === 0 ? (
        <div className="rounded-tarjeta border-2 border-dashed border-dorado bg-papel-claro">
          <EstadoVacio
            titulo="Aún no hay trámites publicados"
            descripcion="La institución todavía no publicó sus trámites. Vuelva a revisar más adelante o comuníquese con ella."
          />
        </div>
      ) : (
        <ul className="grid grid-cols-1 gap-3 md:grid-cols-2 lg:grid-cols-3 lg:gap-4">
          {lista.data.map((tramite) => (
            <li key={tramite.id} className="flex">
              <Tarjeta className="flex-1">
                <article className="flex h-full flex-col gap-2">
                  <h2 className="font-titulo text-lg font-bold lg:text-[1.0625rem] lg:font-normal lg:leading-snug">{tramite.nombre}</h2>
                  <p className="text-base">{`${formatearCosto(tramite.costo)} · ${formatearPlazo(tramite.plazoDiasHabiles)}`}</p>
                  <p className="text-sm text-tinta-suave">{`Área ${tramite.area}`}</p>
                  <Link
                    to={rutaDelTramite(tramite.id)}
                    aria-label={`Ver detalle y requisitos de ${tramite.nombre}`}
                    className="mt-auto min-h-11 self-start py-2 text-base font-semibold text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
                  >
                    Ver detalle y requisitos
                  </Link>
                </article>
              </Tarjeta>
            </li>
          ))}
        </ul>
      )}
    </AnchoDePantalla>
  )
}
