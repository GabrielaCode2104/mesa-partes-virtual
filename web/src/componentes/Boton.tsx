import { Slot } from '@radix-ui/react-slot'
import { cva, type VariantProps } from 'class-variance-authority'
import { useId, type ComponentProps } from 'react'
import { Link } from 'react-router'
import { cn } from './cn'

const estilosDelBoton = cva(
  [
    'inline-flex min-h-11 items-center justify-center gap-2 rounded-control px-5 py-2.5',
    'font-texto text-campo font-semibold transition-colors lg:whitespace-nowrap',
    'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia',
    'disabled:cursor-not-allowed disabled:opacity-60',
  ],
  {
    variants: {
      variante: {
        // Acción principal: lacre con texto sobre papel claro.
        principal: 'bg-lacre text-papel-claro hover:bg-lacre-oscuro',
        // Acción secundaria: contorno en tinta sepia.
        secundario: 'border-2 border-tinta-sepia bg-transparent text-tinta-sepia hover:bg-papel-viejo',
        // Devolución (FR-325): contorno de lacre, distinto de la acción principal y de la secundaria.
        devolucion: 'boton-devolucion border-2 border-lacre bg-transparent text-lacre hover:bg-papel-viejo',
      },
      // RNF-31 (regla 1): ocupa todo el ancho en el celular y mide lo que mide su texto desde 1024 px.
      anchoCompleto: { true: 'w-full lg:w-auto', false: '' },
    },
    defaultVariants: { variante: 'principal', anchoCompleto: false },
  },
)

export interface PropiedadesDelBoton extends ComponentProps<'button'>, VariantProps<typeof estilosDelBoton> {
  /** Muestra el estado de espera: deshabilita el botón y lo marca como ocupado (evita envíos dobles). */
  cargando?: boolean
  /** Usa el hijo (por ejemplo un enlace) como elemento del botón. */
  asChild?: boolean
  /** Deshabilita el botón y muestra por qué, enlazado con `aria-describedby` (FR-325, principio VII). */
  razonDeshabilitado?: string
}

/** Botón con un tamaño táctil mínimo de 44 px, foco visible, razón visible si está deshabilitado y sin doble clic mientras carga. */
export function Boton({
  variante,
  anchoCompleto,
  cargando = false,
  asChild = false,
  razonDeshabilitado,
  className,
  disabled,
  onClick,
  children,
  ...resto
}: PropiedadesDelBoton) {
  const idDeLaRazon = useId()
  const Componente = asChild ? Slot : 'button'
  const conRazon = !asChild && razonDeshabilitado !== undefined && razonDeshabilitado !== ''
  const boton = (
    <Componente
      {...(asChild ? {} : { type: 'button', disabled: disabled === true || cargando || conRazon })}
      aria-busy={cargando || undefined}
      aria-describedby={conRazon ? idDeLaRazon : undefined}
      className={cn(estilosDelBoton({ variante, anchoCompleto }), className)}
      // Un clic mientras carga no hace nada, aunque el padre todavía no haya vuelto a dibujar el botón deshabilitado.
      onClick={cargando ? undefined : onClick}
      {...resto}
    >
      {children}
    </Componente>
  )
  if (!conRazon) {
    return boton
  }
  return (
    <span className="inline-flex flex-col gap-1">
      {boton}
      <span id={idDeLaRazon} className="text-sm text-tinta-sepia">
        {razonDeshabilitado}
      </span>
    </span>
  )
}

const ESTILO_DEL_ENLACE =
  'inline-flex min-h-11 items-center text-base text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia'

/** Enlace subrayado que solo navega (no cambia un estado ni descarga: eso es un botón). */
export function EnlaceDeNavegacion({ className, ...resto }: ComponentProps<typeof Link>) {
  return <Link className={cn(ESTILO_DEL_ENLACE, className)} {...resto} />
}
