import { readdirSync, readFileSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { describe, expect, it } from 'vitest'

// Prueba de contraste de la paleta de RNF-14 (FR-006). Lee los colores de tokens.css para
// que la prueba falle si cambia la paleta, y calcula el contraste con la fórmula de WCAG 2.2.

const MINIMO_TEXTO = 4.5

// Vitest se ejecuta desde web/ (npm test); en jsdom import.meta.url no es una URL de archivo.
const tokens = readFileSync(resolve(process.cwd(), 'src/estilos/tokens.css'), 'utf8')
const componentes = readFileSync(resolve(process.cwd(), 'src/estilos/componentes.css'), 'utf8')

/** Obtiene el color hexadecimal de un token `--color-<nombre>` de tokens.css. */
function colorDe(nombre: string): string {
  const coincidencia = new RegExp(`--color-${nombre}:\\s*(#[0-9a-fA-F]{6})\\b`).exec(tokens)
  if (!coincidencia?.[1]) {
    throw new Error(`No se encontró el token --color-${nombre} en tokens.css`)
  }
  return coincidencia[1]
}

/** Canal sRGB (0-255) a valor lineal, según WCAG 2.2 (definición de luminancia relativa). */
function canalLineal(canal: number): number {
  const c = canal / 255
  return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
}

/** Luminancia relativa: L = 0,2126 R + 0,7152 G + 0,0722 B con canales lineales. */
function luminanciaRelativa(hex: string): number {
  const r = parseInt(hex.slice(1, 3), 16)
  const g = parseInt(hex.slice(3, 5), 16)
  const b = parseInt(hex.slice(5, 7), 16)
  return 0.2126 * canalLineal(r) + 0.7152 * canalLineal(g) + 0.0722 * canalLineal(b)
}

/** Relación de contraste: (L1 + 0,05) / (L2 + 0,05), con L1 la luminancia mayor. */
function contraste(colorA: string, colorB: string): number {
  const la = luminanciaRelativa(colorA)
  const lb = luminanciaRelativa(colorB)
  return (Math.max(la, lb) + 0.05) / (Math.min(la, lb) + 0.05)
}

describe('fórmula de contraste de WCAG 2.2', () => {
  it('da 21:1 entre negro y blanco y 1:1 entre colores iguales', () => {
    expect(contraste('#000000', '#ffffff')).toBeCloseTo(21, 5)
    expect(contraste('#7a2e22', '#7a2e22')).toBeCloseTo(1, 5)
  })
})

describe('contraste de la paleta de RNF-14', () => {
  // Combinaciones de texto y fondo que permite el plan (texto sobre fondo).
  const combinacionesDeTexto: ReadonlyArray<[string, string, string]> = [
    ['tinta-sepia', 'pergamino', 'texto sobre el fondo'],
    ['tinta-sepia', 'papel-viejo', 'texto sobre tarjetas'],
    ['tinta-sepia', 'papel-claro', 'texto sobre campos de formulario'],
    ['lacre', 'pergamino', 'acciones principales sobre el fondo'],
    ['papel-claro', 'lacre', 'texto sobre el botón principal'],
    ['papel-claro', 'lacre-oscuro', 'texto sobre el botón principal en hover'],
    ['cuero-verde', 'pergamino', 'estados positivos sobre el fondo'],
    ['tinta-suave', 'pergamino', 'texto secundario sobre el fondo'],
    ['tinta-tenue', 'pergamino', 'etiquetas y ayudas sobre el fondo'],
    ['tinta-tenue', 'papel-viejo', 'etiquetas y ayudas sobre tarjetas'],
    ['institucion', 'pergamino', 'acento institucional por defecto (FR-006)'],
  ]

  it.each(combinacionesDeTexto)('%s sobre %s alcanza 4,5:1 (%s)', (texto, fondo) => {
    expect(contraste(colorDe(texto), colorDe(fondo))).toBeGreaterThanOrEqual(MINIMO_TEXTO)
  })

  it('el dorado sobre el pergamino no alcanza 4,5:1 y por eso es solo decorativo', () => {
    const relacion = contraste(colorDe('dorado'), colorDe('pergamino'))
    expect(relacion).toBeLessThan(MINIMO_TEXTO)
    // El plan lo documenta como aproximadamente 3:1.
    expect(relacion).toBeGreaterThan(2.5)
  })

  it('ninguna clase usa el dorado como color de texto', () => {
    // `color:` como propiedad propia (no background-color ni border-color) con el dorado.
    const dorado = /(?:^|[\s;{])color\s*:[^;}]*(?:--color-dorado|#a8823f)/im
    expect(dorado.test(componentes)).toBe(false)
  })

  it('ningún .ts ni .tsx de web/src usa el dorado como color de texto', () => {
    // Clase de Tailwind `text-dorado` (con variantes y opacidad), `text-[#a8823f]`,
    // `text-[var(--color-dorado)]` o `color: ...dorado` en estilos en línea.
    const textoDorado =
      /(?:^|[^\w-])text-(?:dorado\b|\[(?:#a8823f|var\(--color-dorado\))[^\]]*\])|(?<![\w-])color\s*:\s*['"`]?[^;,}\n]*(?:--color-dorado|#a8823f)/i

    const infractores = archivosFuente(resolve(process.cwd(), 'src')).filter((ruta) =>
      textoDorado.test(readFileSync(ruta, 'utf8')),
    )
    // Pasa vacía mientras no haya componentes: la lista de infractores debe estar vacía.
    expect(infractores).toEqual([])
  })
})

/** Recorre un directorio y devuelve los .ts y .tsx, excepto las pruebas *.test.ts. */
function archivosFuente(directorio: string): string[] {
  return readdirSync(directorio, { withFileTypes: true }).flatMap((entrada) => {
    const ruta = join(directorio, entrada.name)
    if (entrada.isDirectory()) {
      return archivosFuente(ruta)
    }
    const esFuente = /\.tsx?$/.test(entrada.name) && !/\.test\.ts$/.test(entrada.name)
    return esFuente ? [ruta] : []
  })
}
