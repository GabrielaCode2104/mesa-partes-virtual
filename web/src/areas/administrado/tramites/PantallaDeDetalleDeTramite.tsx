/*
 * Pantalla 38: detalle público de un trámite (T232, FR-205, FR-270, FR-271). Muestra el costo, el plazo y los requisitos, con la
 * carta poder como requisito condicional del apoderado, y avisa que no se pide copia del DNI cuando ningún requisito lo menciona
 * (enmienda 6). No necesita sesión; un trámite
 * inactivo o de otra institución se ve como «ya no está disponible».
 */
import { Link } from 'react-router'
import { clienteDeApi } from '../../../api/cliente'
import { useTramitePublico } from '../../../api/tramites'
import { ErrorDeApi } from '../../../api/errores'
import { Aviso, Boton, DosColumnas, Sello, Tarjeta } from '../../../componentes'
import { RUTAS, rutaDePresentacion } from '../../../rutas/areas'
import { ErrorDeCarga } from '../../institucion/comunes'
import { mencionaElDni } from '../../institucion/tupa/mencionaElDni'
import type { RotuloDelCatalogo } from '../../comun/rotulo'
import { formatearCosto, formatearPlazo, textoDeLaCondicion } from './formatos'

export interface PropiedadesDelDetalle {
  cliente?: typeof clienteDeApi
  tramiteId: string
  rotulo: RotuloDelCatalogo
}

export function PantallaDeDetalleDeTramite({ cliente = clienteDeApi, tramiteId, rotulo }: PropiedadesDelDetalle) {
  const consulta = useTramitePublico(tramiteId, cliente)

  if (consulta.isPending) {
    return (
      <p role="status" aria-busy="true" className="py-6 text-base">
        Cargando el trámite…
      </p>
    )
  }
  if (consulta.isError) {
    if (consulta.error instanceof ErrorDeApi && consulta.error.estado === 404) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-tarjeta border-2 border-dashed border-dorado bg-papel-claro px-4 py-8 text-center">
          <h1 className="font-titulo text-xl font-bold">Este trámite ya no está disponible</h1>
          <p className="max-w-prose text-base text-tinta-suave">
            La institución lo retiró del {rotulo} o todavía no lo publica. Revise los demás trámites del catálogo.
          </p>
          <Boton asChild>
            <Link to={RUTAS.administrado.tramites}>Volver al catálogo</Link>
          </Boton>
        </div>
      )
    }
    return <ErrorDeCarga error={consulta.error} alReintentar={() => void consulta.refetch()} />
  }

  const tramite = consulta.data
  return (
    <div className="flex flex-col gap-4 py-4">
      {/* T382 (RNF-30): el detalle del trámite a la izquierda; los requisitos con el botón, a la derecha. */}
      <DosColumnas
        izquierda={
          <>
            <div>
              <p className="text-xs tracking-[0.2em] text-tinta-tenue">{rotulo.toUpperCase()}</p>
              <h1 className="font-titulo text-2xl leading-snug">{tramite.nombre}</h1>
              <p className="mt-1.5 text-base text-tinta-suave">{tramite.descripcion}</p>
            </div>
            <Tarjeta>
              <dl className="flex flex-wrap gap-x-6 gap-y-2 text-base">
                <div>
                  <dt className="text-sm text-tinta-tenue">Costo</dt>
                  <dd className="font-semibold">{formatearCosto(tramite.costo)}</dd>
                </div>
                <div>
                  <dt className="text-sm text-tinta-tenue">Plazo de atención</dt>
                  <dd>{formatearPlazo(tramite.plazoDiasHabiles)}</dd>
                </div>
                <div>
                  <dt className="text-sm text-tinta-tenue">Área responsable</dt>
                  <dd>{tramite.area}</dd>
                </div>
              </dl>
            </Tarjeta>
          </>
        }
        derecha={
          <>
      <section aria-labelledby="requisitos-del-tramite" className="flex flex-col gap-2">
        <h2 id="requisitos-del-tramite" className="font-titulo text-lg font-bold">
          Requisitos
        </h2>
        <ul aria-label="Requisitos" className="flex flex-col gap-2">
          {tramite.requisitos.map((requisito) => {
            const condicion = textoDeLaCondicion(requisito.condicion)
            return (
              <li key={requisito.id} className="rounded-control border border-filete bg-papel-claro px-3 py-2 text-base">
                <p>
                  {requisito.texto}
                  {/* Enmienda 6: el requisito que no es obligatorio se marca con texto, no solo con color (RNF-14). */}
                  {requisito.obligatorio ? null : <Sello className="ml-2 align-middle">Opcional</Sello>}
                </p>
                {requisito.modalidad === 'declarar' ? <p className="text-sm text-tinta-tenue">Declaración</p> : null}
                {condicion === '' ? null : <p className="text-sm font-semibold text-tinta-sepia">{condicion}</p>}
              </li>
            )
          })}
        </ul>
      </section>
      {/* Enmienda 6: el aviso contradiría a un requisito que sí pide el DNI, así que solo se muestra si ninguno lo menciona. */}
      {tramite.requisitos.some((r) => mencionaElDni(r.texto) || mencionaElDni(r.nombreDocumento)) ? null : (
        <Aviso tono="nota">
          No se pide copia del DNI. Su identidad ya está registrada en su casilla, y la del estudiante se escribe como dato.
        </Aviso>
      )}
      {/* T255: paso 1 de 4 de la presentación; sin sesión, la ruta lleva a iniciar sesión. */}
      <Boton asChild anchoCompleto>
        <Link to={rutaDePresentacion(tramite.id)}>Presentar este trámite</Link>
      </Boton>
          </>
        }
      />
      <Link
        to={RUTAS.administrado.tramites}
        className="min-h-11 self-start py-2 text-base text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
      >
        Volver al catálogo
      </Link>
    </div>
  )
}
