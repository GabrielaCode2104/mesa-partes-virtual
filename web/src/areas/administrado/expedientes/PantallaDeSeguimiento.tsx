/*
 * Pantalla 45: seguimiento del expediente para el administrado (T256, FR-215, FR-233). Muestra el número, el trámite, para quién
 * es, el estado en lenguaje simple con su nota, el plazo y el avance como línea de tiempo (T377, FR-286), sin comentarios internos
 * ni nombres del personal.
 * Enlaza a las constancias del expediente. Uno ajeno o inexistente se informa sin detalles. Con un pago en curso (T364, FR-278)
 * muestra el sello, la advertencia de no pagar otra vez y «Continuar el pago» en lugar de «Pagar ahora». Con costo, el historial de
 * intentos de pago en oraciones (T370, FR-284). Observado, la observación con su plazo y el enlace a «Subsanar la observación» (T293).
 */
import { Link } from 'react-router'
import { clienteDeApi } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { useEstadoDelPago } from '../../../api/pagos'
import { fechaDeLima, fechaYHoraDeLima } from '../../../api/formatoDeFechas'
import { textoDelEstado, useConstanciasDelExpediente, useMiExpediente } from '../../../api/presentacion'
import { Boton, DosColumnas, Sello, Tarjeta } from '../../../componentes'
import { RUTAS, rutaDeLaConstancia, rutaDelPago, rutaDeSubsanar } from '../../../rutas/areas'
import { ErrorDeCarga } from '../../institucion/comunes'
import { HistorialDePagos } from '../pago/HistorialDePagos'
import { AdvertenciaDePagoEnCurso, SelloDePagoEnCurso } from '../pago/PagoEnCurso'
import { Cargando } from '../presentacion/comunes'
import { LineaDeTiempo } from './LineaDeTiempo'

export interface PropiedadesDelSeguimiento {
  cliente?: typeof clienteDeApi
  expedienteId: string
}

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
      {/* T382 (RNF-30): los datos del expediente a la izquierda; el avance, los pagos y las constancias, a la derecha. */}
      <DosColumnas
        izquierda={
          <>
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
      {expediente.estado === 'observado' && expediente.observacion !== undefined ? (
        // T293 (FR-233): la observación vigente con lo que debe corregir y hasta cuándo, y el camino a la pantalla 46.
        <section aria-labelledby="observacion" className="flex flex-col gap-2 rounded-tarjeta border-2 border-lacre p-4">
          <h2 id="observacion" className="font-titulo text-lg">
            Observación
          </h2>
          {expediente.observacion.motivo === undefined ? null : <p className="text-base">{expediente.observacion.motivo}</p>}
          <ul aria-label="Requisitos observados" className="list-disc pl-5 text-base">
            {(expediente.observacion.requisitos ?? []).map((requisito) => (
              <li key={requisito}>{requisito}</li>
            ))}
          </ul>
          {expediente.observacion.subsanarHasta === undefined ? null : (
            <p className="text-base font-semibold">
              {expediente.observacion.vencida === true
                ? `El plazo para subsanar venció el ${fechaYHoraDeLima(expediente.observacion.subsanarHasta)}`
                : `Tiene hasta el ${fechaYHoraDeLima(expediente.observacion.subsanarHasta)} para subsanar.`}
            </p>
          )}
          {/* T409 (enmienda 20, FR-250, FR-294): la observación se notificó en la casilla; el plazo corre desde que surte efecto. */}
          {expediente.observacion.surteEfectoEn === undefined ? null : (
            <p className="text-sm text-tinta-suave">
              {`El plazo para subsanar corre desde que la notificación surte efecto, el ${fechaYHoraDeLima(expediente.observacion.surteEfectoEn)}`}
            </p>
          )}
          {expediente.observacion.vencida === true ? null : (
            <Boton asChild anchoCompleto>
              <Link to={rutaDeSubsanar(expediente.id)}>Subsanar la observación</Link>
            </Boton>
          )}
        </section>
      ) : null}
      {expediente.estado === 'pendiente_pago' ? (
        // T274: pantalla 41; el monto lo toma el servidor del expediente. T364: con un pago en curso, la misma orden.
        <Boton asChild anchoCompleto>
          <Link to={rutaDelPago(expediente.id)}>{pagoEnCurso ? 'Continuar el pago' : 'Pagar ahora'}</Link>
        </Boton>
      ) : null}
          </>
        }
        derecha={
          <>
      <section aria-labelledby="avance" className="flex flex-col gap-2">
        <h2 id="avance" className="font-titulo text-lg">
          Avance
        </h2>
        <LineaDeTiempo pasos={expediente.avance ?? []} />
      </section>
      <Pagos cliente={cliente} expedienteId={expedienteId} conCosto={expediente.costo !== undefined && !/^0+(\.0+)?$/.test(expediente.costo)} />
      <Constancias cliente={cliente} expedienteId={expedienteId} />
          </>
        }
      />
      <Link to={RUTAS.administrado.casilla} className="min-h-11 self-start py-2 text-base text-lacre underline">
        Volver a mi casilla
      </Link>
    </div>
  )
}
