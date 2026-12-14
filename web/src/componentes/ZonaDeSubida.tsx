import type { ChangeEvent } from 'react'
import { Boton } from './Boton'

/*
 * Zona de adjuntar (T503, FR-320, RNF-32): un botón visible «Seleccionar archivo» ligado al campo de archivo y una barra de
 * subida honesta. Los bytes salen antes de que el servidor acepte el archivo, así que la barra no pasa de 99 % hasta que
 * responde bien; si falla, no muestra 100 % y lo dice.
 */

/** Estado de una subida: en curso, terminada con éxito o fallida. */
export interface EstadoDeSubida {
  nombre: string
  porcentaje: number
  estado: 'subiendo' | 'listo' | 'error'
}

/** Porcentaje que se muestra: mientras el servidor no responde bien no pasa de 99 %, y fallida no se da por completa. */
export function porcentajeHonesto(subida: EstadoDeSubida): number {
  if (subida.estado === 'listo') return 100
  return Math.min(subida.porcentaje, 99)
}

export interface PropiedadesDelSelectorDeArchivo {
  id: string
  /** Nombre accesible del campo, por ejemplo «Adjuntar Solicitud». */
  etiqueta: string
  accept: string
  disabled?: boolean
  onChange: (evento: ChangeEvent<HTMLInputElement>) => void
}

/** Botón visible «Seleccionar archivo» (una etiqueta con aspecto de botón) y el campo de archivo oculto al que activa. */
export function SelectorDeArchivo({ id, etiqueta, accept, disabled = false, onChange }: PropiedadesDelSelectorDeArchivo) {
  return (
    <>
      <Boton asChild variante="secundario" className="mt-2 w-fit cursor-pointer has-[:focus-visible]:outline-2">
        <label htmlFor={id}>Seleccionar archivo</label>
      </Boton>
      <input id={id} type="file" aria-label={etiqueta} accept={accept} disabled={disabled} onChange={onChange} className="sr-only" />
    </>
  )
}

/** Barra de la subida: sin 100 % falso y con el aviso de que no se pudo subir. */
export function BarraDeSubida({ subida }: { subida: EstadoDeSubida }) {
  const porcentaje = porcentajeHonesto(subida)
  return (
    <div className="mt-2 flex flex-col gap-1">
      <progress
        aria-label={`Subiendo ${subida.nombre}`}
        aria-valuenow={porcentaje}
        aria-valuemin={0}
        aria-valuemax={100}
        max={100}
        value={porcentaje}
        className="w-full"
      />
      {subida.estado === 'error' ? (
        <p className="text-sm text-lacre">{`No se pudo subir ${subida.nombre}`}</p>
      ) : (
        <p className="text-sm">{subida.estado === 'listo' ? `Subido ${subida.nombre}` : `Subiendo… ${porcentaje} %`}</p>
      )}
    </div>
  )
}
