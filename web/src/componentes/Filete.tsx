import { cn } from './cn'

/** Filete (RNF-14): línea dorada con un rombo central. Solo decorativo: no transmite información. */
export function Filete({ className }: { className?: string }) {
  return <hr aria-hidden="true" className={cn('filete', className)} />
}
