/*
 * Retorno de Mercado Pago: pantallas 42 («estamos confirmando») y 43 (resultado) (T274; FR-219, FR-220, FR-259, FR-265). Volver de
 * Mercado Pago no confirma nada: la pantalla **solo lee** el estado que guardó el servidor al procesar el webhook firmado, y no mira
 * ni reenvía lo que Mercado Pago agrega a la dirección (`status`, `payment_id`…). Mientras el pago siga pendiente consulta cada
 * pocos segundos; si tarda demasiado pide no pagar otra vez y ofrece ir al expediente.
 */
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { CircleAlert, Clock } from 'lucide-react'
import { useEffect } from 'react'
import { Link } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { claveDelEstadoDelPago } from '../../../api/pagos'
import { fechaLarga, useMiExpediente } from '../../../api/presentacion'
import { Aviso, Boton, Sello, Tarjeta } from '../../../componentes'
import { rutaDeLaConstancia, rutaDelExpediente, rutaDelPago } from '../../../rutas/areas'
import { Cargando } from '../presentacion/comunes'

interface Propiedades {
  expedienteId: string
  cliente?: typeof clienteDeApi
  /** Espera entre consultas mientras el pago siga pendiente. */
  intervaloMs?: number
  /** Consultas automáticas antes de mostrar «Su pago aún no se confirma». */
  intentosMaximos?: number
}

const MOTIVO_POR_DEFECTO = 'Mercado Pago no aprobó el pago.'

export function PantallaDeRetornoDelPago({ expedienteId, cliente = clienteDeApi, intervaloMs = 3000, intentosMaximos = 10 }: Propiedades) {
  const clienteDeConsultas = useQueryClient()
  const expediente = useMiExpediente(expedienteId, cliente)
  const estado = useQuery({
    queryKey: claveDelEstadoDelPago(expedienteId),
    queryFn: () => resolver(cliente.GET('/expedientes/{expedienteId}/pagos/estado', { params: { path: { expedienteId } } })),
    refetchInterval: (consulta) => {
      const actual = consulta.state.data?.estado
      const pendiente = actual === undefined || actual === 'pendiente' || actual === 'sin_pago'
      return pendiente && consulta.state.dataUpdateCount < intentosMaximos ? intervaloMs : false
    },
  })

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
  if (estado.isError) {
    return (
      <div className="flex flex-col gap-4 py-4">
        <Aviso tono="error">No pudimos consultar el estado de su pago. Si Mercado Pago le cobró, el pago se confirmará solo. No pague otra vez.</Aviso>
        <Boton variante="secundario" anchoCompleto onClick={() => void estado.refetch()}>
          Actualizar estado
        </Boton>
      </div>
    )
  }

  const pago = estado.data
  const numero = expediente.data?.numero
  const alExpediente = rutaDelExpediente(expedienteId)

  if (pago.pagoRecibidoConExpedienteArchivado === true) {
    return (
      <div className="flex flex-col gap-4 py-4">
        <h1 className="font-titulo text-xl leading-snug">Recibimos su pago, pero el expediente ya estaba archivado</h1>
        <Aviso>
          <p className="font-semibold">Pago recibido con expediente archivado</p>
          <p>
            Su pago quedó registrado y <strong>la institución evaluará la devolución</strong>. No pague otra vez. Le avisaremos por
            correo y SMS.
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
    return (
      <div className="flex flex-col gap-4 py-4">
        <Sello className="self-center">Pagado</Sello>
        <h1 className="font-titulo text-2xl leading-snug">Recibimos su pago</h1>
        {numero === undefined ? null : (
          <Tarjeta>
            <dl className="grid grid-cols-[max-content_1fr] gap-x-3.5 gap-y-2 text-base">
              <dt className="text-tinta-suave">Expediente</dt>
              <dd className="font-semibold">{numero}</dd>
            </dl>
          </Tarjeta>
        )}
        <Aviso tono="exito">
          Su expediente pasó a revisión en mesa de partes.
          {venceEn === undefined ? ' El plazo de atención empezó a contar.' : ` El plazo de atención empezó a contar y vence el ${fechaLarga(venceEn)}.`}
        </Aviso>
        {pago.constanciaPagoId === undefined ? null : (
          <Boton asChild anchoCompleto>
            <Link to={rutaDeLaConstancia(pago.constanciaPagoId)}>Ver el comprobante de pago</Link>
          </Boton>
        )}
        <Boton asChild variante="secundario" anchoCompleto>
          <Link to={alExpediente}>Ver mi expediente</Link>
        </Boton>
      </div>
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
          nuevo; no necesita presentar el trámite otra vez.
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
  const actualizar = (
    <Boton variante="secundario" anchoCompleto cargando={estado.isFetching} onClick={() => void estado.refetch()}>
      Actualizar estado
    </Boton>
  )
  // `dataUpdatedAt` se lee para volver a pintar con cada consulta, aunque la respuesta no cambie.
  const consultas = estado.dataUpdatedAt > 0 ? (clienteDeConsultas.getQueryState(claveDelEstadoDelPago(expedienteId))?.dataUpdateCount ?? 0) : 0
  if (consultas >= intentosMaximos) {
    return (
      <div className="flex flex-col gap-4 py-4">
        <Clock aria-hidden="true" className="size-12 text-tinta-suave" />
        <h1 className="font-titulo text-2xl leading-snug">Su pago aún no se confirma</h1>
        <Aviso>
          No pague otra vez: podría cobrarle dos veces. Si Mercado Pago le cobró, su pago se confirmará solo y se lo avisaremos por correo y
          SMS.
        </Aviso>
        <p className="text-base text-tinta-suave">Puede cerrar esta pantalla. Revise el estado en su casilla en unos minutos.</p>
        <Boton asChild anchoCompleto>
          <Link to={alExpediente}>Ir a mi expediente</Link>
        </Boton>
        {actualizar}
      </div>
    )
  }
  return (
    <div role="status" className="flex flex-col items-center gap-4 py-10 text-center">
      <div aria-hidden="true" className="size-14 animate-spin rounded-full border-[5px] border-filete border-t-lacre" />
      <h1 className="font-titulo text-2xl leading-snug">Estamos confirmando su pago</h1>
      <p className="text-base text-tinta-suave">
        Volver de Mercado Pago no basta para confirmar el pago: esperamos el aviso seguro del proveedor. Suele tardar unos segundos.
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
