import { Slot } from '@radix-ui/react-slot'
import { cva, type VariantProps } from 'class-variance-authority'
import type { ComponentProps } from 'react'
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
}

/** Botón con un tamaño táctil mínimo de 44 px y foco visible. */
export function Boton({ variante, anchoCompleto, cargando = false, asChild = false, className, disabled, children, ...resto }: PropiedadesDelBoton) {
  const Componente = asChild ? Slot : 'button'
  return (
    <Componente
      {...(asChild ? {} : { type: 'button', disabled: disabled === true || cargando })}
      aria-busy={cargando || undefined}
      className={cn(estilosDelBoton({ variante, anchoCompleto }), className)}
      {...resto}
    >
      {children}
    </Componente>
  )
}
