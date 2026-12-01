/*
 * Contraste del color institucional (T086, FR-006, RNF-14). El color de cada institución se usa como acento sobre el
 * pergamino; para que el texto sea legible debe cumplir WCAG AA (4,5:1). La API repite la comprobación
 * (`contraste_insuficiente`); aquí se avisa antes de enviar.
 */

/** Fondo de la interfaz (token `--color-pergamino`). */
export const COLOR_DE_FONDO = '#f3ebdd'

/** Contraste mínimo de WCAG AA para texto normal. */
export const CONTRASTE_MINIMO = 4.5

function canalLineal(canal: number): number {
  const c = canal / 255
  return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
}

function luminancia(hex: string): number {
  const r = Number.parseInt(hex.slice(1, 3), 16)
  const g = Number.parseInt(hex.slice(3, 5), 16)
  const b = Number.parseInt(hex.slice(5, 7), 16)
  return 0.2126 * canalLineal(r) + 0.7152 * canalLineal(g) + 0.0722 * canalLineal(b)
}

/** Razón de contraste de WCAG entre dos colores `#rrggbb`: (L1 + 0,05) / (L2 + 0,05), con L1 la luminancia mayor. */
export function razonDeContraste(colorA: string, colorB: string): number {
  const a = luminancia(colorA)
  const b = luminancia(colorB)
  return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05)
}

/** Indica si el color tiene contraste suficiente para texto sobre el pergamino. */
export function contrasteSuficiente(color: string): boolean {
  return /^#[0-9a-fA-F]{6}$/.test(color) && razonDeContraste(color, COLOR_DE_FONDO) >= CONTRASTE_MINIMO
}
