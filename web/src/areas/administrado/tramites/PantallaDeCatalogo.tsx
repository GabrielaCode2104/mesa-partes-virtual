/*
 * Pantalla 37: catálogo público de trámites (T232, FR-205, FR-274). No necesita sesión: muestra los trámites activos de la
 * institución con su costo, plazo y área. El rótulo es «TUPA» en las instituciones públicas y «Tarifario» en las privadas.
 */
import { Link } from 'react-router'
import { clienteDeApi } from '../../../api/cliente'
import { useTramitesPublicos } from '../../../api/tramites'
import { EstadoVacio, Tarjeta } from '../../../componentes'
import { rutaDelTramite } from '../../../rutas/areas'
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
    <div className="flex flex-col gap-4 py-4">
      <div>
        <h1 className="font-titulo text-2xl leading-snug">Trámites · {rotulo}</h1>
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
        <ul className="flex flex-col gap-3">
          {lista.data.map((tramite) => (
            <li key={tramite.id}>
              <Tarjeta>
                <article className="flex flex-col gap-2">
                  <h2 className="font-titulo text-lg font-bold">{tramite.nombre}</h2>
                  <p className="text-base text-tinta-suave">{tramite.descripcion}</p>
                  <dl className="flex flex-wrap gap-x-5 gap-y-1 text-base">
                    <div>
                      <dt className="sr-only">Costo</dt>
                      <dd className="font-semibold">{formatearCosto(tramite.costo)}</dd>
                    </div>
                    <div>
                      <dt className="sr-only">Plazo</dt>
                      <dd>{formatearPlazo(tramite.plazoDiasHabiles)}</dd>
                    </div>
                    <div>
                      <dt className="sr-only">Área</dt>
                      <dd>{tramite.area}</dd>
                    </div>
                  </dl>
                  <Link
                    to={rutaDelTramite(tramite.id)}
                    aria-label={`Ver detalle y requisitos de ${tramite.nombre}`}
                    className="min-h-11 self-start py-2 text-base font-semibold text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
                  >
                    Ver detalle y requisitos
                  </Link>
                </article>
              </Tarjeta>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
