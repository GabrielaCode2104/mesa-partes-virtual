/*
 * Historial de intentos de pago del seguimiento (T370, enmienda 9, FR-284). Cada intento es una oración en lenguaje simple con la
 * fecha y la hora de su último cambio en la hora de Lima, del más reciente al más antiguo, por ejemplo «Pago rechazado el
 * 03/12/2026 a las 3:39 p. m. El banco emisor rechazó el pago.». Un intento pendiente que ya no es el último no se completó.
 */
import { fechaYHoraDeLima } from '../../../api/formatoDeFechas'
import type { EstadoDePago } from '../../../api/pagos'

type Intento = NonNullable<EstadoDePago['intentos']>[number]

const MOTIVO_POR_DEFECTO = 'El pago no se pudo completar.'

/** Agrega el punto final si el texto no lo trae ya (las horas terminan en «a. m.» o «p. m.»). */
function conPunto(texto: string): string {
  return texto.endsWith('.') ? texto : `${texto}.`
}

/** La oración de un intento; `esElUltimo` distingue un pendiente en curso de uno que no se completó. */
export function oracionDelIntento(intento: Intento, esElUltimo: boolean): string {
  const cuando = fechaYHoraDeLima(intento.ocurridoEn)
  switch (intento.estado) {
    case 'aprobado':
      return conPunto(`Pago aprobado el ${cuando}`)
    case 'rechazado':
      return `${conPunto(`Pago rechazado el ${cuando}`)} ${intento.motivoRechazo ?? MOTIVO_POR_DEFECTO}`
    case 'reembolsado':
      return conPunto(`Pago devuelto el ${cuando}`)
    default:
      return `${conPunto(`Pago iniciado el ${cuando}`)} ${esElUltimo ? 'Aún no se confirma.' : 'No se completó.'}`
  }
}

export function HistorialDePagos({ intentos }: { intentos: readonly Intento[] }) {
  if (intentos.length === 0) {
    return null
  }
  return (
    <section aria-labelledby="historial-de-pagos" className="flex flex-col gap-2">
      <h2 id="historial-de-pagos" className="font-titulo text-lg">
        Pagos
      </h2>
      <ul aria-label="Historial de pagos" className="flex flex-col gap-1.5 text-base">
        {intentos.map((intento, indice) => (
          <li key={`${intento.estado}-${intento.ocurridoEn}`}>{oracionDelIntento(intento, indice === 0)}</li>
        ))}
      </ul>
    </section>
  )
}
