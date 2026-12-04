/*
 * Pantalla 45: seguimiento del expediente para el administrado (T256, FR-215, FR-233). Muestra el número, el trámite, para quién
 * es, el estado en lenguaje simple con su nota, el plazo y el avance por pasos, sin comentarios internos ni nombres del personal.
 * Enlaza a las constancias del expediente. Uno ajeno o inexistente se informa sin detalles. Con un pago en curso (T364, FR-278)
 * muestra el sello, la advertencia de no pagar otra vez y «Continuar el pago» en lugar de «Pagar ahora». Con costo, el historial de
 * intentos de pago en oraciones (T370, FR-284).
 */
import { Link } from 'react-router'
import { clienteDeApi } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { useEstadoDelPago } from '../../../api/pagos'
import { fechaDeLima } from '../../../api/formatoDeFechas'
import { textoDelEstado, useConstanciasDelExpediente, useMiExpediente } from '../../../api/presentacion'
import { Boton, Sello, Tarjeta } from '../../../componentes'
import { RUTAS, rutaDeLaConstancia, rutaDelPago } from '../../../rutas/areas'
import { ErrorDeCarga } from '../../institucion/comunes'
import { HistorialDePagos } from '../pago/HistorialDePagos'
import { AdvertenciaDePagoEnCurso, SelloDePagoEnCurso } from '../pago/PagoEnCurso'
import { Cargando } from '../presentacion/comunes'

export interface PropiedadesDelSeguimiento {
  cliente?: typeof clienteDeApi
  expedienteId: string
}

const ESTADOS_DEL_PASO = { hecho: 'hecho', actual: 'en curso', pendiente: 'pendiente' } as const

export const TITULOS_DE_CONSTANCIA: Record<string, string> = {
  presentacion: 'Constancia de presentación',
  pago: 'Constancia de pago',
  notificacion: 'Constancia de notificación',
}

function Constancias({ cliente, expedienteId }: { cliente: typeof clienteDeApi; expedienteId: string }) {
  const constancias = useConstanciasDelExpediente(expedienteId, cliente)
  if (constancias.data === undefined || constancias.data.length === 0) {
    return null
  }
  return (
    <section aria-labelledby="constancias" className="flex flex-col gap-2">
      <h2 id="constancias" className="font-titulo text-lg">
        Constancias
      </h2>
      <ul className="flex flex-col gap-1">
        {constancias.data.map((constancia) => (
          <li key={constancia.id}>
            <Link to={rutaDeLaConstancia(constancia.id)} className="inline-flex min-h-11 items-center text-base text-lacre underline">
              {TITULOS_DE_CONSTANCIA[constancia.tipo] ?? 'Constancia'}
            </Link>
          </li>
        ))}
      </ul>
    </section>
  )
}

/** Historial de intentos de pago (T370, FR-284); solo se consulta si el trámite tiene costo. */
function Pagos({ cliente, expedienteId, conCosto }: { cliente: typeof clienteDeApi; expedienteId: string; conCosto: boolean }) {
  const estado = useEstadoDelPago(expedienteId, cliente, conCosto)
  return conCosto && estado.data?.intentos !== undefined ? <HistorialDePagos intentos={estado.data.intentos} /> : null
}

export function PantallaDeSeguimiento({ cliente = clienteDeApi, expedienteId }: PropiedadesDelSeguimiento) {
  const consulta = useMiExpediente(expedienteId, cliente)

  if (consulta.isPending) {
    return <Cargando texto="Cargando su expediente…" />
  }
  if (consulta.isError) {
    if (consulta.error instanceof ErrorDeApi && consulta.error.estado === 404) {
      return (
        <div className="flex flex-col items-center gap-3 rounded-tarjeta border-2 border-dashed border-dorado bg-papel-claro px-4 py-8 text-center">
          <h1 className="font-titulo text-xl font-bold">No encontramos este expediente</h1>
          <p className="max-w-prose text-base text-tinta-suave">Revise sus solicitudes en la casilla. Ahí están todos los expedientes que presentó.</p>
          <Boton asChild>
            <Link to={RUTAS.administrado.casilla}>Ir a mi casilla</Link>
          </Boton>
        </div>
      )
    }
    return <ErrorDeCarga error={consulta.error} alReintentar={() => void consulta.refetch()} />
  }

  const expediente = consulta.data
  const pagoEnCurso = expediente.estado === 'pendiente_pago' && expediente.pagoEnCurso === true
  return (
    <div className="flex flex-col gap-4 py-4">
      <div>
        <p className="text-base text-tinta-suave">{expediente.tramite}</p>
        <h1 className="font-titulo text-2xl leading-snug">{`Expediente ${expediente.numero}`}</h1>
        {expediente.paraBeneficiario ? <p className="mt-1 text-base">{`Para ${expediente.paraBeneficiario}`}</p> : null}
      </div>
      <Tarjeta>
        <div className="flex flex-wrap gap-2">
          <Sello className="self-start">{textoDelEstado(expediente.estado)}</Sello>
          {pagoEnCurso ? <SelloDePagoEnCurso className="self-start" /> : null}
        </div>
        <p className="mt-2 text-base">{expediente.nota}</p>
        {pagoEnCurso ? <AdvertenciaDePagoEnCurso className="mt-2 text-base text-tinta-sepia" /> : null}
        <p className="mt-2 text-sm text-tinta-suave">{`Presentado el ${fechaDeLima(expediente.presentadoEn ?? expediente.actualizadoEn)}`}</p>
        <p className="text-sm text-tinta-suave">
          {expediente.plazoSuspendido
            ? 'El plazo está suspendido mientras usted corrige lo observado.'
            : expediente.venceEn
              ? `Plazo de atención hasta el ${fechaDeLima(expediente.venceEn)}`
              : 'El plazo de atención empieza cuando se confirme el pago.'}
        </p>
      </Tarjeta>
      {expediente.estado === 'pendiente_pago' ? (
        // T274: pantalla 41; el monto lo toma el servidor del expediente. T364: con un pago en curso, la misma orden.
        <Boton asChild anchoCompleto>
          <Link to={rutaDelPago(expediente.id)}>{pagoEnCurso ? 'Continuar el pago' : 'Pagar ahora'}</Link>
        </Boton>
      ) : null}
      <section aria-labelledby="avance" className="flex flex-col gap-2">
        <h2 id="avance" className="font-titulo text-lg">
          Avance
        </h2>
        <ol aria-label="Avance del trámite" className="flex flex-col gap-1.5">
          {(expediente.avance ?? []).map((paso, indice) => {
            const estado = paso.estado ?? 'pendiente'
            return (
              <li
                key={paso.nombre ?? indice}
                aria-current={estado === 'actual' ? 'step' : undefined}
                className={estado === 'actual' ? 'font-semibold text-tinta-sepia' : estado === 'hecho' ? 'text-cuero-verde' : 'text-tinta-tenue'}
              >
                {`${paso.nombre ?? ''} (${ESTADOS_DEL_PASO[estado]})`}
              </li>
            )
          })}
        </ol>
      </section>
      <Pagos cliente={cliente} expedienteId={expedienteId} conCosto={expediente.costo !== undefined && !/^0+(\.0+)?$/.test(expediente.costo)} />
      <Constancias cliente={cliente} expedienteId={expedienteId} />
      <Link to={RUTAS.administrado.casilla} className="min-h-11 self-start py-2 text-base text-lacre underline">
        Volver a mi casilla
      </Link>
    </div>
  )
}
