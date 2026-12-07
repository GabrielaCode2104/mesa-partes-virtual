/*
 * Datos de un pago aprobado (T369, enmienda 9, FR-283) para la pantalla 43 y la constancia de pago: monto, fecha y hora de
 * aprobación en la hora de Lima, medio de pago en lenguaje simple y número de operación de Mercado Pago. Sin datos de la tarjeta
 * ni del pagador. En toda la interfaz se dice «constancia de pago», nunca «comprobante», que en el Perú es término de la SUNAT.
 */
import { fechaDeLima, horaDeLima } from '../../../api/formatoDeFechas'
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
}

/**
 * Filas de etiqueta y valor del pago aprobado (T417, RNF-31): el que la usa las pone dentro de su propia lista, junto al número de
 * expediente. La fecha y la hora van como «03/12/2026, 10:20 a. m.» y el número de operación no se parte en dos líneas.
 */
export function DatosDelPago({ pago }: Propiedades) {
  return (
    <>
      <dt className="text-tinta-suave">Monto</dt>
      <dd className="font-semibold">{formatearCosto(pago.monto)}</dd>
      <dt className="text-tinta-suave">Fecha y hora</dt>
      <dd className="font-semibold">{`${fechaDeLima(pago.aprobadoEn)}, ${horaDeLima(pago.aprobadoEn)}`}</dd>
      <dt className="text-tinta-suave">Medio de pago</dt>
      <dd className="font-semibold">{MEDIOS_DE_PAGO[pago.medio]}</dd>
      {pago.numeroOperacion === undefined ? null : (
        <>
          <dt className="text-tinta-suave">N.º de operación de Mercado Pago</dt>
          <dd className="whitespace-nowrap font-semibold">{pago.numeroOperacion}</dd>
        </>
      )}
    </>
  )
}
