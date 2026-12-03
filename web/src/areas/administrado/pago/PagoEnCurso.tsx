/*
 * Pago en curso (T364, FR-278, observación 2 de la enmienda 9): el sello y la advertencia que muestran la casilla (pantalla 44) y el
 * seguimiento (pantalla 45) cuando el último intento de pago sigue pendiente con su orden vigente. «Continuar el pago» lleva a la
 * pantalla 41, y el servidor devuelve la misma orden (`reutilizado`), así que no se abre un segundo cobro.
 */
import { Sello } from '../../../componentes'

/** El mismo texto que la pantalla de retorno, para que la persona lo reconozca. */
export const ADVERTENCIA_DE_PAGO_EN_CURSO = 'Si ya pagó, espere la confirmación. No pague otra vez porque el cobro podría repetirse.'

export function SelloDePagoEnCurso({ className }: { className?: string }) {
  return (
    <Sello tono="aviso" className={className}>
      Pago en curso
    </Sello>
  )
}

export function AdvertenciaDePagoEnCurso({ className }: { className?: string }) {
  return <p className={className ?? 'text-sm text-tinta-sepia'}>{ADVERTENCIA_DE_PAGO_EN_CURSO}</p>
}
