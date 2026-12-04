import { readFileSync } from 'node:fs'
import { relative, resolve, sep } from 'node:path'
import { describe, expect, it } from 'vitest'
import { archivosDeProduccion, textosConPuntuacionProhibida } from './detectorDePuntuacion'

/*
 * RNF-29 a (T372, observación 10): ningún texto visible de la web usa dos puntos ni punto y coma dentro de una oración.
 * Valen los dos puntos de las horas, de las direcciones y de los rótulos de un dato aislado (el texto termina en «:»).
 * Si esta prueba falla, reescriba el texto como dos oraciones o con otra construcción.
 */

const RAIZ_DE_LA_SPA = resolve(process.cwd(), 'src')

/**
 * Excepciones de rótulo: la línea del horario escribe el día como rótulo de un dato aislado («Lunes a viernes: 8:00 a. m. a 1:00 p. m.»),
 * no una oración. Cada excepción se identifica por archivo y texto exacto.
 */
const EXCEPCIONES = new Set(['areas/institucion/formatos.ts → {}: {}'])

function rutaRelativa(ruta: string): string {
  return relative(RAIZ_DE_LA_SPA, ruta).split(sep).join('/')
}

describe('detector de puntuación prohibida (RNF-29 a)', () => {
  it.each([
    [`const t = 'Revise esto: falta un dato'`, ['Revise esto: falta un dato']],
    [`const t = "Primero esto; luego aquello"`, ['Primero esto; luego aquello']],
    ['const t = `Estado: ${estado}`', ['Estado: {}']],
    [`const el = <p>Recuerde lo siguiente: pague a tiempo.</p>`, ['Recuerde lo siguiente: pague a tiempo.']],
    [`const el = <input aria-label="Nota: breve" />`, ['Nota: breve']],
  ])('detecta la puntuación prohibida en %s', (codigo, esperado) => {
    expect(textosConPuntuacionProhibida(codigo, 'x.tsx')).toEqual(esperado)
  })

  it.each([
    `const t = 'Vence a las 3:27 p. m.'`,
    `const t = 'Fecha:'`,
    `const el = <dt>Número:</dt>`,
    `const url = 'https://ejemplo.pe/ruta'`,
    `const clases = 'sm:flex hover:bg-muted'`,
    `import x from './a:b c'`,
    `type Estado = 'a: b'`,
    `const t = 'Una oración. Otra oración.'`,
    `// Comentario: no es un texto visible; tampoco este`,
  ])('no marca %s', (codigo) => {
    expect(textosConPuntuacionProhibida(codigo, 'x.tsx')).toEqual([])
  })
})

describe('textos visibles de la web (RNF-29 a)', () => {
  it('se vigilan los archivos de producción y no las pruebas ni los tipos generados', () => {
    const archivos = archivosDeProduccion(RAIZ_DE_LA_SPA).map(rutaRelativa)

    expect(archivos).toContain('areas/administrado/expedientes/PantallaDeSeguimiento.tsx')
    expect(archivos.filter((a) => /\.test\.|\.d\.ts$|^pruebas\//.test(a))).toEqual([])
  })

  it('ningún texto de web/src usa dos puntos ni punto y coma dentro de una oración', () => {
    const infractores = archivosDeProduccion(RAIZ_DE_LA_SPA)
      .flatMap((ruta) => textosConPuntuacionProhibida(readFileSync(ruta, 'utf8'), ruta).map((texto) => `${rutaRelativa(ruta)} → ${texto}`))
      .filter((infractor) => !EXCEPCIONES.has(infractor))

    expect(infractores).toEqual([])
  })
})
