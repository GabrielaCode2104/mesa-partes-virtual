/*
 * Retorno de Mercado Pago: pantallas 42 («estamos confirmando») y 43 (resultado) (T274; FR-219, FR-220, FR-259, FR-265). Volver de
 * Mercado Pago no confirma nada: la pantalla **solo lee** el estado que guardó el servidor al procesar el webhook firmado, y no mira
 * ni reenvía lo que Mercado Pago agrega a la dirección (`status`, `payment_id`…). Mientras el pago siga pendiente consulta cada
 * 3 segundos, también con la pestaña en segundo plano. A los 60 segundos medidos con el reloj desde que se abre (no por cantidad de
 * consultas) pide no pagar otra vez y ofrece ir al expediente; cada visita empieza su propia cuenta (T367, FR-281).
 */
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { CircleAlert, CircleCheck, Clock } from 'lucide-react'
import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { CODIGO_TIEMPO_AGOTADO, ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import { claveDelEstadoDelPago, type EstadoDePago, reconsultarPago } from '../../../api/pagos'
import { fechaYHoraDeLima, finDeOracion, horaDeLima } from '../../../api/formatoDeFechas'
import { useMiExpediente } from '../../../api/presentacion'
import { AnchoDePantalla, Aviso, Boton, Sello } from '../../../componentes'
import { rutaDeLaConstancia, rutaDelExpediente, rutaDelPago } from '../../../rutas/areas'
import { useAvisosPorSms } from '../../comun/ContextoDeInstitucion'
import { porCorreoYSms } from '../../comun/avisosPorSms'
import { Cargando } from '../presentacion/comunes'
import { DatosDelPago, NO_REEMPLAZA_LA_BOLETA } from './DatosDelPago'

interface Propiedades {
  expedienteId: string
  cliente?: typeof clienteDeApi
  /** Espera entre consultas mientras el pago siga pendiente. */
  intervaloMs?: number
  /** Tiempo, medido con el reloj desde que se abre la pantalla, antes de mostrar «Su pago aún no se confirma». */
  limiteMs?: number
  /** Pausa de «Actualizar estado» entre un clic y el siguiente. */
  pausaEntreClicsMs?: number
}

const MOTIVO_POR_DEFECTO = 'Mercado Pago no aprobó el pago.'

/**
 * Si ya pasaron `limiteMs` desde que se montó la pantalla (T367, FR-281). Cuenta con el reloj, no con consultas ni con la caché, así
 * que cada visita empieza su propia cuenta. Además del temporizador, que el navegador demora en segundo plano, revisa el reloj al
 * volver a la pestaña.
 */
function useEsperaVencida(limiteMs: number): boolean {
  const [inicio] = useState(() => Date.now())
  const [vencida, setVencida] = useState(() => limiteMs <= 0)
  useEffect(() => {
    if (vencida) {
      return undefined
    }
    const revisar = () => {
      if (Date.now() - inicio >= limiteMs) {
        setVencida(true)
      }
    }
    const temporizador = setTimeout(() => setVencida(true), Math.max(0, inicio + limiteMs - Date.now()))
    document.addEventListener('visibilitychange', revisar)
    window.addEventListener('focus', revisar)
    return () => {
      clearTimeout(temporizador)
      document.removeEventListener('visibilitychange', revisar)
      window.removeEventListener('focus', revisar)
    }
  }, [inicio, limiteMs, vencida])
  return vencida
}

/** «Actualizar estado» (FR-281): «Consultando…» mientras consulta, luego la hora de la última consulta y una pausa entre clics. */
function useActualizacionManual(consultar: () => Promise<unknown>, pausaMs: number) {
  const [consultando, setConsultando] = useState(false)
  const [enPausa, setEnPausa] = useState(false)
  const [ultima, setUltima] = useState<Date | null>(null)
  useEffect(() => {
    if (!enPausa) {
      return undefined
    }
    const temporizador = setTimeout(() => setEnPausa(false), pausaMs)
    return () => clearTimeout(temporizador)
  }, [enPausa, pausaMs])

  const actualizar = async () => {
    setEnPausa(true)
    setConsultando(true)
    try {
      await consultar()
    } finally {
      setConsultando(false)
      setUltima(new Date())
    }
  }
  return { consultando, enPausa, ultima, actualizar }
}

export function PantallaDeRetornoDelPago({
  expedienteId,
  cliente = clienteDeApi,
  intervaloMs = 3000,
  limiteMs = 60_000,
  pausaEntreClicsMs = 5000,
}: Propiedades) {
  const expediente = useMiExpediente(expedienteId, cliente)
  const porMedios = porCorreoYSms(useAvisosPorSms())
  const vencida = useEsperaVencida(limiteMs)
  const estado = useQuery({
    queryKey: claveDelEstadoDelPago(expedienteId),
    queryFn: () => resolver(cliente.GET('/expedientes/{expedienteId}/pagos/estado', { params: { path: { expedienteId } } })),
    refetchInterval: (consulta) => {
      const actual = consulta.state.data?.estado
      const pendiente = actual === undefined || actual === 'pendiente' || actual === 'sin_pago'
      return pendiente && !vencida ? intervaloMs : false
    },
    refetchIntervalInBackground: true,
  })
  const clienteDeConsultas = useQueryClient()
  // T508 (FR-321): «Actualizar estado» pide al servidor que consulte a Mercado Pago y deja su respuesta como el estado de la pantalla.
  // Si Mercado Pago no responde, el estado no cambia y se avisa debajo del botón.
  const [falloDeLaConsulta, setFalloDeLaConsulta] = useState<string | null>(null)
  const reconsultar = async () => {
    setFalloDeLaConsulta(null)
    try {
      clienteDeConsultas.setQueryData(claveDelEstadoDelPago(expedienteId), await reconsultarPago(expedienteId, cliente))
    } catch (fallo) {
      setFalloDeLaConsulta(fallo instanceof ErrorDeApi ? fallo.codigo : '')
    }
  }
  const manual = useActualizacionManual(reconsultar, pausaEntreClicsMs)
  const actualizar = (
    <div className="flex w-full flex-col items-center gap-1">
      <Boton variante="secundario" anchoCompleto cargando={manual.consultando} disabled={manual.enPausa} onClick={() => void manual.actualizar()}>
        {manual.consultando ? 'Consultando…' : 'Actualizar estado'}
      </Boton>
      {falloDeLaConsulta === null ? null : <Aviso tono="error">{mensajeParaCodigo(falloDeLaConsulta === '' ? undefined : falloDeLaConsulta)}</Aviso>}
      {manual.ultima === null || manual.consultando ? null : (
        <p className="text-sm text-tinta-suave">{`Última consulta a las ${horaDeLima(manual.ultima)}`}</p>
      )}
    </div>
  )

  const resultado = estado.data?.estado
  const refrescarExpediente = expediente.refetch
  // Al confirmarse, el expediente cambió (en revisión y con plazo): se vuelve a leer.
  useEffect(() => {
    if (resultado === 'aprobado') {
      void refrescarExpediente()
    }
  }, [resultado, refrescarExpediente])

  if (estado.isPending) {
    return <Cargando texto="Consultando el estado de su pago…" />
  }
  // T523 (FR-337): un tiempo agotado del cliente es un resultado desconocido, no un error final; el sondeo sigue y solo el reloj de 60 s cierra la espera.
  const sinRespuesta = estado.isError && estado.error instanceof ErrorDeApi && estado.error.codigo === CODIGO_TIEMPO_AGOTADO
  if (estado.isError && !sinRespuesta) {
    return (
      <div className="flex flex-col gap-4 py-4">
        <Aviso tono="error">No pudimos consultar el estado de su pago. Si Mercado Pago le cobró, el pago se confirmará solo. No pague otra vez.</Aviso>
        {actualizar}
      </div>
    )
  }

  // Sin ninguna respuesta todavía (la primera consulta agotó el tiempo), se trata como pendiente.
  const pago: EstadoDePago = estado.data ?? { estado: 'pendiente', expedienteEstado: 'pendiente_pago' }
  const numero = expediente.data?.numero
  const alExpediente = rutaDelExpediente(expedienteId)

  if (pago.pagoRecibidoConExpedienteArchivado === true) {
    return (
      <div className="flex flex-col gap-4 py-4">
        <h1 className="font-titulo text-xl leading-snug">Recibimos su pago, pero el expediente ya estaba archivado</h1>
        <Aviso>
          <p className="font-semibold">Pago recibido con expediente archivado</p>
          <p>
            Su pago quedó registrado y <strong>la institución evaluará la devolución</strong>. No pague otra vez. Le avisaremos {porMedios}.
          </p>
        </Aviso>
        <Boton asChild anchoCompleto>
          <Link to={alExpediente}>Ver mi expediente</Link>
        </Boton>
      </div>
    )
  }

  if (pago.estado === 'aprobado') {
    const venceEn = expediente.data?.venceEn
    // T417 (RNF-31, lienzo versión 41): tarjeta de 45 rem; «Ver la constancia de pago» es la única acción principal.
    return (
      <AnchoDePantalla ancho="asistente" className="flex flex-col gap-4 py-4 lg:py-0">
        <section className="flex flex-col gap-5 lg:rounded-tarjeta lg:border lg:border-filete lg:bg-pergamino lg:px-9 lg:py-8">
          <div className="flex items-center justify-between gap-4">
            <div className="flex items-center gap-3.5">
              <CircleCheck aria-hidden="true" className="size-10 shrink-0 text-cuero-verde" strokeWidth={1.8} />
              <h1 className="font-titulo text-2xl leading-snug lg:font-normal">Recibimos su pago</h1>
            </div>
            <Sello>Pagado</Sello>
          </div>
          {numero === undefined && pago.pagoAprobado === undefined ? null : (
            <dl className="flex flex-col gap-2 text-base lg:grid lg:grid-cols-[16rem_minmax(0,1fr)] lg:gap-x-5 lg:gap-y-3">
              {numero === undefined ? null : (
                <>
                  <dt className="text-tinta-suave">Expediente</dt>
                  <dd className="whitespace-nowrap font-semibold">{numero}</dd>
                </>
              )}
              {pago.pagoAprobado === undefined ? null : <DatosDelPago pago={pago.pagoAprobado} />}
            </dl>
          )}
          <p className="text-base leading-normal">
            Su expediente pasó a revisión en mesa de partes.
            {venceEn === undefined ? ' El plazo de atención empezó a contar.' : ` ${finDeOracion(`El plazo de atención empezó a contar y vence el ${fechaYHoraDeLima(venceEn)}`)}`}
          </p>
          <p className="text-sm text-tinta-suave">{NO_REEMPLAZA_LA_BOLETA}</p>
          <div className="flex flex-col gap-3 lg:flex-row lg:items-center lg:gap-6">
            {pago.constanciaPagoId === undefined ? null : (
              <Boton asChild anchoCompleto>
                <Link to={rutaDeLaConstancia(pago.constanciaPagoId)}>Ver la constancia de pago</Link>
              </Boton>
            )}
            <Link to={alExpediente} className="inline-flex min-h-11 items-center text-base text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia">
              Ver mi expediente
            </Link>
          </div>
        </section>
      </AnchoDePantalla>
    )
  }

  if (pago.estado === 'rechazado') {
    return (
      <div className="flex flex-col gap-4 py-4">
        <CircleAlert aria-hidden="true" className="size-12 text-lacre" />
        <h1 className="font-titulo text-2xl leading-snug">El pago no se completó</h1>
        <Aviso tono="error">
          <p className="font-semibold">Motivo</p>
          <p>{`${pago.motivoRechazo ?? MOTIVO_POR_DEFECTO} No se le cobró nada.`}</p>
        </Aviso>
        <p className="text-base">
          {numero === undefined ? 'Su expediente' : <>Su expediente <strong>{numero}</strong></>} sigue pendiente de pago. Puede intentarlo de
          nuevo. No necesita presentar el trámite otra vez.
        </p>
        <Boton asChild anchoCompleto>
          <Link to={rutaDelPago(expedienteId)}>Intentar pagar de nuevo</Link>
        </Boton>
        <Boton asChild variante="secundario" anchoCompleto>
          <Link to={alExpediente}>Ver mi expediente</Link>
        </Boton>
      </div>
    )
  }

  if (pago.estado === 'reembolsado') {
    return (
      <div className="flex flex-col gap-4 py-4">
        <h1 className="font-titulo text-2xl leading-snug">Su pago fue reembolsado</h1>
        <Aviso>Mercado Pago devolvió este pago. Revise el estado de su expediente en la casilla.</Aviso>
        <Boton asChild anchoCompleto>
          <Link to={alExpediente}>Ver mi expediente</Link>
        </Boton>
      </div>
    )
  }

  // Pendiente o sin pago: el servidor aún no recibió el aviso firmado.
  if (vencida) {
    return (
      <div className="flex flex-col gap-4 py-4">
        <Clock aria-hidden="true" className="size-12 text-tinta-suave" />
        <h1 className="font-titulo text-2xl leading-snug">Su pago aún no se confirma</h1>
        <Aviso>
          No pague otra vez, porque podría cobrarle dos veces. Si Mercado Pago le cobró, su pago se confirmará solo y se lo avisaremos {porMedios}.
        </Aviso>
        <p className="text-base text-tinta-suave">Puede cerrar esta pantalla. Revise el estado en su casilla en unos minutos.</p>
        <Boton asChild anchoCompleto>
          <Link to={alExpediente}>Ir a mi expediente</Link>
        </Boton>
        {actualizar}
        {/* T508: la pantalla de pago reutiliza la orden vigente, así que volver a ella no crea otra ni cobra dos veces (FR-277). */}
        <Boton asChild variante="secundario" anchoCompleto>
          <Link to={rutaDelPago(expedienteId)}>Volver a intentar el pago</Link>
        </Boton>
      </div>
    )
  }
  return (
    <div role="status" className="flex flex-col items-center gap-4 py-10 text-center">
      <div aria-hidden="true" className="size-14 animate-spin rounded-full border-[5px] border-filete border-t-lacre" />
      <h1 className="font-titulo text-2xl leading-snug">Estamos confirmando su pago</h1>
      <p className="text-base text-tinta-suave">
        Volver de Mercado Pago no basta para confirmar el pago. Esperamos el aviso seguro del proveedor. Suele tardar unos segundos.
      </p>
      {numero === undefined ? null : (
        <p className="text-base">
          Expediente <strong>{numero}</strong>
        </p>
      )}
      {actualizar}
    </div>
  )
}
