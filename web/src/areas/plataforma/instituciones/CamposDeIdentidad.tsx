/*
 * Campos de la identidad de una institución (T086, pantallas 8 y 14): nombre, tipo, logotipo y color. Los usan el registro
 * y la edición. El subdominio solo se elige al registrar: su corrección con redirección está diferida (FR-042).
 */
import type { UseFormRegisterReturn } from 'react-hook-form'
import { z } from 'zod'
import { CampoDeFormulario } from '../../../componentes'
import { contrasteSuficiente } from './contraste'
import { TIPOS_DE_LOGOTIPO } from './logotipo'

export const esquemaDeIdentidad = z.object({
  nombre: z
    .string()
    .trim()
    .min(3, 'Escriba el nombre de la institución (al menos 3 caracteres).')
    .max(150, 'El nombre puede tener hasta 150 caracteres.'),
  tipo: z.enum(['publica', 'privada']),
  colorInstitucional: z
    .string()
    .regex(/^#[0-9a-fA-F]{6}$/, 'Elija un color válido.')
    .refine(contrasteSuficiente, 'Elija un color más oscuro. Debe cumplir el contraste AA.'),
})

export type DatosDeIdentidad = z.infer<typeof esquemaDeIdentidad>
export type CampoDeIdentidad = keyof DatosDeIdentidad

export interface PropiedadesDeCamposDeIdentidad {
  registrar: (campo: CampoDeIdentidad) => UseFormRegisterReturn
  errores: { nombre?: string | undefined; colorInstitucional?: string | undefined }
  /** Color elegido, para informar su contraste. */
  color: string
  errorDeLogotipo?: string | undefined
  alElegirLogotipo: (archivo: File | null) => void
  /** Vista previa del logotipo ya ajustado (la versión que se sube), o nulo si no hay. */
  vistaDelLogotipo?: string | null | undefined
  /** El navegador todavía está ajustando la imagen elegida. */
  ajustandoElLogotipo?: boolean | undefined
}

export function CamposDeIdentidad({
  registrar,
  errores,
  color,
  errorDeLogotipo,
  alElegirLogotipo,
  vistaDelLogotipo = null,
  ajustandoElLogotipo = false,
}: PropiedadesDeCamposDeIdentidad) {
  const suficiente = contrasteSuficiente(color)

  return (
    <>
      <CampoDeFormulario etiqueta="Nombre de la institución" autoComplete="off" error={errores.nombre} {...registrar('nombre')} />
      <fieldset className="flex flex-col gap-2">
        <legend className="mb-1 font-texto text-base font-semibold">Tipo</legend>
        <label className="flex min-h-11 items-center gap-3 text-base">
          <input type="radio" value="publica" className="size-5 accent-lacre" {...registrar('tipo')} />
          <span>Pública (usa TUPA)</span>
        </label>
        <label className="flex min-h-11 items-center gap-3 text-base">
          <input type="radio" value="privada" className="size-5 accent-lacre" {...registrar('tipo')} />
          <span>Privada (usa tarifario)</span>
        </label>
      </fieldset>
      <CampoDeFormulario
        etiqueta="Logotipo"
        ayuda="PNG, JPEG o WebP de cualquier tamaño. El navegador lo ajusta solo, no hace falta prepararlo. No se aceptan archivos SVG."
        type="file"
        accept={TIPOS_DE_LOGOTIPO.join(',')}
        error={errorDeLogotipo}
        onChange={(evento) => alElegirLogotipo(evento.target.files?.[0] ?? null)}
      />
      {ajustandoElLogotipo ? (
        <p role="status" className="text-sm text-tinta-suave">
          Ajustando la imagen…
        </p>
      ) : null}
      {vistaDelLogotipo !== null ? (
        <figure className="flex flex-col items-start gap-2">
          <img
            src={vistaDelLogotipo}
            alt="Vista previa del logotipo ajustado"
            className="size-32 rounded-tarjeta border border-filete"
          />
          <figcaption className="text-sm text-tinta-suave">
            Así se guardará, centrado en un cuadrado de 512 × 512 píxeles con el fondo de la plataforma.
          </figcaption>
        </figure>
      ) : null}
      <CampoDeFormulario
        etiqueta="Color institucional"
        ayuda={
          suficiente
            ? 'Contraste suficiente con el pergamino para texto (WCAG AA).'
            : 'Contraste insuficiente con el pergamino. Elija un color más oscuro.'
        }
        type="color"
        className="h-12 w-28 cursor-pointer p-1"
        error={errores.colorInstitucional}
        {...registrar('colorInstitucional')}
      />
    </>
  )
}
