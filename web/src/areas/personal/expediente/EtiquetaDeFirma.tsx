/*
 * Etiqueta de firma del director (T500, FR-326): «Firmado electrónicamente por [nombre], [cargo], [área]» con la fecha y hora, el
 * resultado, la huella SHA-256 del original, el código de verificación y la leyenda de que es una firma electrónica simple. Sale de
 * lo congelado al firmar, así que es la misma en la pantalla del director, la hoja de ruta, la constancia y el PDF entregado.
 */
import { fechaYHoraDeLima } from '../../../api/formatoDeFechas'
import type { ExpedienteDeGestion } from '../../../api/gestion'

type Etiqueta = NonNullable<NonNullable<ExpedienteDeGestion['firma']>['etiqueta']>

const RESULTADOS: Record<string, string> = { aprobado: 'Aprobado', denegado: 'Denegado' }

export function EtiquetaDeFirma({ etiqueta }: { etiqueta: Etiqueta }) {
  return (
    <div role="group" aria-label="Etiqueta de firma" className="flex flex-col gap-1 rounded-tarjeta border-2 border-lacre p-3">
      <p className="text-base font-semibold">{etiqueta.texto}</p>
      <p className="text-base">{`${etiqueta.fechaYHora ?? fechaYHoraDeLima(etiqueta.firmadoEn)} · ${RESULTADOS[etiqueta.resultado] ?? etiqueta.resultado}`}</p>
      <p className="break-all text-sm">{`SHA-256 del original ${etiqueta.sha256}`}</p>
      <p className="text-sm">{`Código de verificación ${etiqueta.codigoDeVerificacion}`}</p>
      <p className="text-sm text-tinta-suave">{etiqueta.leyenda}</p>
    </div>
  )
}
