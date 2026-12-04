/*
 * Datos de un pago aprobado (T369, enmienda 9, FR-283) para la pantalla 43 y la constancia de pago: monto, fecha y hora de
 * aprobación en la hora de Lima, medio de pago en lenguaje simple y número de operación de Mercado Pago. Sin datos de la tarjeta
 * ni del pagador. En toda la interfaz se dice «constancia de pago», nunca «comprobante», que en el Perú es término de la SUNAT.
 */
import { fechaYHoraDeLima } from '../../../api/formatoDeFechas'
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
      <dd>{fechaYHoraDeLima(pago.aprobadoEn)}</dd>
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
