/*
 * Datos de un pago aprobado (T369, enmienda 9, FR-283) para la pantalla 43 y la constancia de pago: monto, fecha y hora de
 * aprobación en la hora de Lima, medio de pago en lenguaje simple y número de operación de Mercado Pago. Sin datos de la tarjeta
 * ni del pagador. En toda la interfaz se dice «constancia de pago», nunca «comprobante», que en el Perú es término de la SUNAT.
 */
import type { MedioDePago, PagoAprobado } from '../../../api/pagos'
import { formatearCosto } from '../tramites/formatos'

/** La línea que lleva siempre la constancia de pago (FR-283). */
export const NO_REEMPLAZA_LA_BOLETA = 'Esta constancia no reemplaza la boleta o el recibo de la institución.'

export const MEDIOS_DE_PAGO: Record<MedioDePago, string> = {
  tarjeta: 'Tarjeta',
  yape: 'Yape',
  dinero_en_cuenta: 'Dinero en cuenta de Mercado Pago',
  otro: 'Otro medio',
}

const FECHA = new Intl.DateTimeFormat('es-PE', { timeZone: 'America/Lima', day: '2-digit', month: '2-digit', year: 'numeric' })
const HORA = new Intl.DateTimeFormat('es-PE', { timeZone: 'America/Lima', hour: 'numeric', minute: '2-digit', hour12: true })

/** «03/12/2026 a las 3:27 p. m.», en la hora de Lima. */
export function fechaYHoraDelPago(iso: string): string {
  const instante = new Date(iso)
  return `${FECHA.format(instante)} a las ${HORA.format(instante)}`
}

interface Propiedades {
  pago: PagoAprobado
  className?: string
}

export function DatosDelPago({ pago, className }: Propiedades) {
  return (
    <dl className={className ?? 'grid grid-cols-[max-content_1fr] gap-x-3.5 gap-y-2 text-base'}>
      <dt className="text-tinta-suave">Monto pagado</dt>
      <dd className="font-semibold">{formatearCosto(pago.monto)}</dd>
      <dt className="text-tinta-suave">Fecha y hora</dt>
      <dd>{fechaYHoraDelPago(pago.aprobadoEn)}</dd>
      <dt className="text-tinta-suave">Medio de pago</dt>
      <dd>{MEDIOS_DE_PAGO[pago.medio]}</dd>
      {pago.numeroOperacion === undefined ? null : (
        <>
          <dt className="text-tinta-suave">Número de operación</dt>
          <dd className="font-mono">{pago.numeroOperacion}</dd>
        </>
      )}
    </dl>
  )
}
