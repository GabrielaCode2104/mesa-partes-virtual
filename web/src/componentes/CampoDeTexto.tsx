/*
 * Campo de texto de varias líneas (T291, T293): motivo, indicación y comentarios del personal y del administrado. Mantiene lo de
 * todo campo del proyecto (RNF-14, RNF-16): etiqueta asociada, error enlazado con `aria-describedby` y anunciado, y el límite de
 * 500 caracteres que el contrato exige a estos textos.
 */
import { useId, type Ref } from 'react'
import { cn } from './cn'

/** Largo máximo que el contrato admite al motivo, a la indicación y al comentario (`maxLength: 500`). */
export const LARGO_MAXIMO_DEL_TEXTO = 500

export interface PropiedadesDelCampoDeTexto {
  etiqueta: string
  valor: string
  alCambiar: (valor: string) => void
  error?: string | undefined
  ayuda?: string
  requerido?: boolean
  referencia?: Ref<HTMLTextAreaElement>
}

export function CampoDeTexto({ etiqueta, valor, alCambiar, error, ayuda, requerido = false, referencia }: PropiedadesDelCampoDeTexto) {
  const id = useId()
  const idDeAyuda = `${id}-ayuda`
  const idDelError = `${id}-error`
  const descripcion = [ayuda ? idDeAyuda : undefined, error ? idDelError : undefined].filter(Boolean).join(' ')

  return (
    <div className="flex flex-col gap-1.5">
      <label htmlFor={id} className="font-texto text-base font-semibold text-tinta-sepia">
        {etiqueta}
      </label>
      {ayuda ? (
        <p id={idDeAyuda} className="text-sm text-tinta-tenue">
          {ayuda}
        </p>
      ) : null}
      <textarea
        id={id}
        ref={referencia}
        value={valor}
        rows={3}
        maxLength={LARGO_MAXIMO_DEL_TEXTO}
        required={requerido}
        aria-invalid={error ? true : undefined}
        aria-describedby={descripcion || undefined}
        onChange={(evento) => alCambiar(evento.target.value)}
        className={cn(
          'min-h-24 rounded-control border-2 bg-papel-claro px-3 py-2 font-texto text-campo text-tinta-sepia',
          'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia',
          error ? 'border-lacre' : 'border-borde-campo',
        )}
      />
      {error ? (
        <p id={idDelError} role="alert" className="text-sm font-semibold text-lacre">
          {error}
        </p>
      ) : null}
    </div>
  )
}
