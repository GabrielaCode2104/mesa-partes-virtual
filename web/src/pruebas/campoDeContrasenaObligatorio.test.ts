import { readdirSync, readFileSync } from 'node:fs'
import { join, relative, resolve, sep } from 'node:path'
import { describe, expect, it } from 'vitest'

/*
 * RNF-15 (T145): todo campo de contraseña de la SPA usa el componente compartido `CampoDeContrasena`, que es el único
 * archivo que puede declarar `type="password"`. Así las pantallas futuras (registro, restablecimiento, cambio de contraseña
 * y las demás) llevan siempre el botón de mostrar u ocultar. Si esta prueba falla, reemplace el campo por `CampoDeContrasena`.
 */

const RAIZ_DE_LA_SPA = resolve(process.cwd(), 'src')

/** Único archivo de producción que puede declarar un campo de contraseña. Los archivos de prueba no se vigilan (ver `archivosDeCodigo`). */
const PERMITIDOS = new Set(['componentes/CampoDeContrasena.tsx'])

/** `type="password"`, `type='password'`, `type={'password'}`, `type: 'password'` y `type={visible ? 'text' : 'password'}`. */
const TIPO_CONTRASENA = /\btype\s*(?:[=:]\s*\{?\s*["'`]password["'`]|=\s*\{[^}\n]*["'`]password["'`])/

function archivosDeCodigo(carpeta: string): string[] {
  return readdirSync(carpeta, { withFileTypes: true }).flatMap((entrada) => {
    const ruta = join(carpeta, entrada.name)
    if (entrada.isDirectory()) return archivosDeCodigo(ruta)
    // La regla vigila el código de producción: se excluyen las pruebas (*.test.ts, *.test.tsx), que pueden consultar el campo.
    const esPrueba = /\.test\.(ts|tsx|js|jsx)$/.test(entrada.name)
    return /\.(ts|tsx|js|jsx|html)$/.test(entrada.name) && !entrada.name.endsWith('.d.ts') && !esPrueba ? [ruta] : []
  })
}

function rutaRelativa(ruta: string): string {
  return relative(RAIZ_DE_LA_SPA, ruta).split(sep).join('/')
}

describe('campos de contraseña (RNF-15)', () => {
  it('ningún archivo de web/src usa type="password" fuera de CampoDeContrasena', () => {
    const infractores = archivosDeCodigo(RAIZ_DE_LA_SPA)
      .filter((ruta) => !PERMITIDOS.has(rutaRelativa(ruta)))
      .filter((ruta) => TIPO_CONTRASENA.test(readFileSync(ruta, 'utf8')))
      .map(rutaRelativa)

    expect(infractores, 'Use CampoDeContrasena (src/componentes) en lugar de declarar type="password".').toEqual([])
  })

  it('el patrón detecta las formas habituales de declarar el campo', () => {
    for (const codigo of [`<input type="password" />`, `<input type='password'/>`, `<input type={'password'} />`, `{ type: 'password' }`, `<input type={visible ? 'text' : 'password'} />`]) {
      expect(TIPO_CONTRASENA.test(codigo), codigo).toBe(true)
    }
    expect(TIPO_CONTRASENA.test(`<input type="text" />`)).toBe(false)
    expect(TIPO_CONTRASENA.test(`toHaveAttribute('type', 'password')`)).toBe(false)
  })

  it('CampoDeContrasena existe y es el que declara el tipo', () => {
    const componente = readFileSync(join(RAIZ_DE_LA_SPA, 'componentes', 'CampoDeContrasena.tsx'), 'utf8')
    expect(componente).toMatch(/password/)
  })
})
