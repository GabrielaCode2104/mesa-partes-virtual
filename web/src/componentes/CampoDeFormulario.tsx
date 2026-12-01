import { useId, type ComponentProps, type ReactNode } from 'react'
import { cn } from './cn'

export interface PropiedadesDelCampo extends Omit<ComponentProps<'input'>, 'id'> {
  /** Etiqueta visible; todo campo la lleva asociada (no se usa solo el texto de ejemplo). */
  etiqueta: string
  /** Mensaje de error en español; si existe, el campo se marca como inválido. */
  error?: string | undefined
  /** Ayuda breve bajo la etiqueta (por ejemplo, el formato esperado). */
  ayuda?: string
  id?: string
  /** Control que se superpone al borde derecho del campo (por ejemplo, el botón de mostrar la contraseña, RNF-15). */
  accion?: ReactNode
}

/**
 * Campo de formulario accesible (RNF-14): etiqueta asociada con `htmlFor`, ayuda y error enlazados con
 * `aria-describedby`, `aria-invalid` cuando hay error y el error anunciado con `role="alert"`. Compatible con
 * `react-hook-form` (`{...register('campo')}`) porque reenvía `ref`, `name` y los eventos al `input`.
 */
export function CampoDeFormulario({ etiqueta, error, ayuda, id, className, accion, ...resto }: PropiedadesDelCampo) {
  const idGenerado = useId()
  const idDelCampo = id ?? idGenerado
  const idDeAyuda = `${idDelCampo}-ayuda`
  const idDelError = `${idDelCampo}-error`
  const descripcion = [ayuda ? idDeAyuda : undefined, error ? idDelError : undefined].filter(Boolean).join(' ')

  return (
    <div className="flex flex-col gap-1.5">
      <label htmlFor={idDelCampo} className="font-texto text-base font-semibold text-tinta-sepia">
        {etiqueta}
      </label>
      {ayuda ? (
        <p id={idDeAyuda} className="text-sm text-tinta-tenue">
          {ayuda}
        </p>
      ) : null}
      <div className="relative flex flex-col">
        <input
          {...resto}
          id={idDelCampo}
          aria-invalid={error ? true : undefined}
          aria-describedby={descripcion || undefined}
          className={cn(
            'min-h-11 rounded-control border-2 bg-papel-claro px-3 py-2 font-texto text-campo text-tinta-sepia',
            'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia',
            error ? 'border-lacre' : 'border-borde-campo',
            className,
          )}
        />
        {accion}
      </div>
      {error ? (
        <p id={idDelError} role="alert" className="text-sm font-semibold text-lacre">
          {error}
        </p>
      ) : null}
    </div>
  )
}
