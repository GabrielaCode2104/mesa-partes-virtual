/*
 * Pantalla 38: detalle público de un trámite (T232, FR-205, FR-270, FR-271). Muestra el costo, el plazo y los requisitos, con la
 * carta poder como requisito condicional del apoderado, y avisa que no se pide copia del DNI cuando ningún requisito lo menciona
 * (enmienda 6). No necesita sesión; un trámite
 * inactivo o de otra institución se ve como «ya no está disponible».
 *
 * T414 (RNF-31, lienzo versión 41): en escritorio, migas de pan, un ancho de 65 rem, los requisitos a la izquierda y una tarjeta
 * lateral de 300 px con el costo, el plazo, el área y «Presentar este trámite» al ancho de su texto.
 */
import { Link } from 'react-router'
import { clienteDeApi } from '../../../api/cliente'
import { useTramitePublico } from '../../../api/tramites'
import { ErrorDeApi } from '../../../api/errores'
import { AnchoDePantalla, Aviso, Boton, MigasDePan, Sello } from '../../../componentes'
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
  const conCosto = formatearCosto(tramite.costo) !== 'Gratuito'
  return (
    <AnchoDePantalla ancho="catalogo" className="flex flex-col gap-4 py-4 lg:gap-5 lg:py-0">
      <MigasDePan
        elementos={[
          { etiqueta: 'Inicio', ruta: RUTAS.administrado.portada },
          { etiqueta: 'Trámites', ruta: RUTAS.administrado.tramites },
          { etiqueta: tramite.nombre },
        ]}
      />
      <div className="flex flex-col gap-4 lg:grid lg:grid-cols-[minmax(0,1fr)_18.75rem] lg:items-start lg:gap-7">
        <div className="flex min-w-0 flex-col gap-4">
          <div>
            <p className="text-xs tracking-[0.2em] text-tinta-tenue">{rotulo.toUpperCase()}</p>
            <h1 className="font-titulo text-2xl leading-snug lg:text-[1.75rem] lg:font-normal">{tramite.nombre}</h1>
            <p className="mt-1.5 text-base text-tinta-suave lg:text-[1.0625rem]">{tramite.descripcion}</p>
          </div>
          <section aria-labelledby="requisitos-del-tramite" className="flex flex-col gap-2">
            <h2 id="requisitos-del-tramite" className="font-titulo text-lg font-bold lg:font-normal">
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
        </div>
        <aside
          aria-label="Resumen del trámite"
          className="flex flex-col gap-4 rounded-tarjeta border border-filete bg-papel-viejo p-4 lg:bg-pergamino lg:p-5"
        >
          <dl className="flex flex-col gap-3 text-base">
            <div>
              <dt className="text-sm text-tinta-suave">Costo</dt>
              <dd className="text-xl font-semibold">{formatearCosto(tramite.costo)}</dd>
            </div>
            <div>
              <dt className="text-sm text-tinta-suave">Plazo</dt>
              <dd className="font-semibold">{formatearPlazo(tramite.plazoDiasHabiles)}</dd>
            </div>
            <div>
              <dt className="text-sm text-tinta-suave">Área</dt>
              <dd className="font-semibold">{tramite.area}</dd>
            </div>
          </dl>
          {/* T255: paso 1 de 4 de la presentación; sin sesión, la ruta lleva a iniciar sesión. */}
          <Boton asChild anchoCompleto>
            <Link to={rutaDePresentacion(tramite.id)}>Presentar este trámite</Link>
          </Boton>
          {conCosto ? (
            <p className="text-sm leading-snug text-tinta-suave">Si el trámite se deniega, el pago no se devuelve automáticamente.</p>
          ) : null}
        </aside>
      </div>
    </AnchoDePantalla>
  )
}
