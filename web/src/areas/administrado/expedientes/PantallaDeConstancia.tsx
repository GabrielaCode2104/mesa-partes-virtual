/*
 * Pantalla 48: constancia con código de verificación (T256, FR-211, FR-225, FR-244, R-206, RNF-23). Muestra la institución, el tipo,
 * el número de expediente, el trámite, la fecha de emisión, el código en grupos de cuatro y la huella SHA-256, sin datos personales.
 * «Imprimir o guardar en PDF» abre el diálogo del navegador; la hoja `impresion.css` deja solo la constancia en una hoja A4. La de
 * notificación dice cuándo surte efecto y, si es después de emitida, que se depositó fuera del horario de atención (T409, FR-250).
 */
import { Printer } from 'lucide-react'
import { Link } from 'react-router'
import { clienteDeApi } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { fechaYHoraDeLima } from '../../../api/formatoDeFechas'
import { useConstancia } from '../../../api/presentacion'
import { Boton } from '../../../componentes'
import { RUTAS } from '../../../rutas/areas'
import '../../../estilos/impresion.css'
import { useLogotipoDeLaInstitucion } from '../../comun/ContextoDeInstitucion'
import { ErrorDeCarga } from '../../institucion/comunes'
import { MEDIOS_DE_PAGO, NO_REEMPLAZA_LA_BOLETA } from '../pago/DatosDelPago'
import { Cargando } from '../presentacion/comunes'
import { formatearCosto } from '../tramites/formatos'
import { TITULOS_DE_CONSTANCIA } from './PantallaDeSeguimiento'

export interface PropiedadesDeLaConstancia {
  cliente?: typeof clienteDeApi
  constanciaId: string
}

export function PantallaDeConstancia({ cliente = clienteDeApi, constanciaId }: PropiedadesDeLaConstancia) {
  const consulta = useConstancia(constanciaId, cliente)
  const logotipo = useLogotipoDeLaInstitucion()

  if (consulta.isPending) {
    return <Cargando texto="Cargando la constancia…" />
  }
  if (consulta.isError) {
    if (consulta.error instanceof ErrorDeApi && consulta.error.estado === 404) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-tarjeta border-2 border-dashed border-dorado bg-papel-claro px-4 py-8 text-center">
          <h1 className="font-titulo text-xl font-bold">No encontramos esta constancia</h1>
          <p className="max-w-prose text-base text-tinta-suave">Sus constancias están en el seguimiento de cada expediente, dentro de su casilla.</p>
          <Boton asChild>
            <Link to={RUTAS.administrado.casilla}>Ir a mi casilla</Link>
          </Boton>
        </div>
      )
    }
    return <ErrorDeCarga error={consulta.error} alReintentar={() => void consulta.refetch()} />
  }

  const constancia = consulta.data
  const titulo = TITULOS_DE_CONSTANCIA[constancia.tipo] ?? 'Constancia'
  return (
    <div className="flex flex-col gap-4 py-4">
      <article
        aria-labelledby="titulo-de-la-constancia"
        className="constancia-imprimible flex flex-col gap-3 rounded-tarjeta border-2 border-tinta-sepia bg-papel-claro px-5 py-6"
      >
        {logotipo === undefined ? null : (
          <img src={logotipo.logotipoUrl} alt={`Escudo de ${logotipo.nombre}`} className="escudo mx-auto h-16 w-auto max-w-40 object-contain" />
        )}
        <h1 id="titulo-de-la-constancia" className="text-center font-titulo text-2xl">
          {titulo}
        </h1>
        <dl className="flex flex-col gap-2 text-base">
          <div>
            <dt className="text-sm text-tinta-tenue">Institución</dt>
            <dd>{constancia.institucion}</dd>
          </div>
          <div>
            <dt className="text-sm text-tinta-tenue">Número de expediente</dt>
            <dd className="font-titulo text-xl">{constancia.numeroExpediente}</dd>
          </div>
          {constancia.detalle ? (
            <div>
              <dt className="text-sm text-tinta-tenue">Trámite</dt>
              <dd>{constancia.detalle}</dd>
            </div>
          ) : null}
          <div>
            <dt className="text-sm text-tinta-tenue">Emitida el</dt>
            <dd>{fechaYHoraDeLima(constancia.emitidaEn)}</dd>
          </div>
          {/* T409 (enmienda 20, FR-250, FR-294): la constancia de notificación dice cuándo surte efecto. */}
          {constancia.tipo === 'notificacion' && constancia.surteEfectoEn !== undefined ? (
            <div>
              <dt className="text-sm text-tinta-tenue">Surte efecto el</dt>
              <dd>{fechaYHoraDeLima(constancia.surteEfectoEn)}</dd>
            </div>
          ) : null}
          {constancia.tipo === 'pago' && constancia.pago !== undefined ? (
            <>
              <div>
                <dt className="text-sm text-tinta-tenue">Monto pagado</dt>
                <dd className="font-titulo text-xl">{formatearCosto(constancia.pago.monto)}</dd>
              </div>
              <div>
                <dt className="text-sm text-tinta-tenue">Fecha y hora del pago</dt>
                <dd>{fechaYHoraDeLima(constancia.pago.aprobadoEn)}</dd>
              </div>
              <div>
                <dt className="text-sm text-tinta-tenue">Medio de pago</dt>
                <dd>{MEDIOS_DE_PAGO[constancia.pago.medio]}</dd>
              </div>
              {constancia.pago.numeroOperacion === undefined ? null : (
                <div>
                  <dt className="text-sm text-tinta-tenue">Número de operación de Mercado Pago</dt>
                  <dd className="font-mono">{constancia.pago.numeroOperacion}</dd>
                </div>
              )}
            </>
          ) : null}
          <div>
            <dt className="text-sm text-tinta-tenue">Código de verificación</dt>
            <dd className="font-mono text-xl tracking-widest">{constancia.codigo}</dd>
          </div>
          <div>
            <dt className="text-sm text-tinta-tenue">Huella del documento (SHA-256)</dt>
            <dd className="huella font-mono text-xs break-all">{constancia.huella}</dd>
          </div>
        </dl>
        {constancia.tipo === 'pago' ? <p className="text-sm font-semibold">{NO_REEMPLAZA_LA_BOLETA}</p> : null}
        {constancia.tipo === 'notificacion' &&
        constancia.surteEfectoEn !== undefined &&
        Date.parse(constancia.surteEfectoEn) > Date.parse(constancia.emitidaEn) ? (
          <p className="text-sm font-semibold">
            Se depositó fuera del horario de atención y surte efecto a primera hora del siguiente día hábil.
          </p>
        ) : null}
        <p className="text-sm text-tinta-suave">
          Esta constancia no lleva datos personales. Con el número de expediente y el código, la institución puede comprobar que es auténtica.
        </p>
      </article>
      <Boton className="no-imprimir" anchoCompleto onClick={() => window.print()}>
        <Printer aria-hidden="true" className="size-5" />
        Imprimir o guardar en PDF
      </Boton>
      <Link to={RUTAS.administrado.casilla} className="no-imprimir min-h-11 self-start py-2 text-base text-lacre underline">
        Volver a mi casilla
      </Link>
    </div>
  )
}
