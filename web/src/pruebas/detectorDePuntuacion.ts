import { readdirSync } from 'node:fs'
import { join } from 'node:path'
import ts from 'typescript'

/*
 * Detector de la regla RNF-29 a (T372): busca en el código de la web los textos que usan dos puntos o punto y coma dentro de
 * una oración. Recorre el árbol sintáctico, así que no mira comentarios, importaciones ni tipos literales. Solo sirve a las pruebas.
 */

/** Dos puntos seguidos de un espacio y más texto (los de las horas, las direcciones y los rótulos al final no cuentan) o un punto y coma. */
const PUNTUACION_PROHIBIDA = /;|:\s+\S/

/** Marca del lugar de una expresión dentro de una plantilla, para que `Estado: ${x}` se vea como una oración. */
const MARCA_DE_EXPRESION = '{}'

/** Textos de producción: se excluyen las pruebas, los tipos generados y la carpeta de ayudas de prueba. */
export function archivosDeProduccion(carpeta: string, raiz: string = carpeta): string[] {
  return readdirSync(carpeta, { withFileTypes: true }).flatMap((entrada) => {
    const ruta = join(carpeta, entrada.name)
    if (entrada.isDirectory()) return entrada.name === 'pruebas' && carpeta === raiz ? [] : archivosDeProduccion(ruta, raiz)
    const esPrueba = /\.test\.(ts|tsx)$/.test(entrada.name)
    return /\.(ts|tsx)$/.test(entrada.name) && !entrada.name.endsWith('.d.ts') && !esPrueba ? [ruta] : []
  })
}

/** Textos del código (cadenas, plantillas y texto de JSX) que usan dos puntos o punto y coma dentro de una oración. */
export function textosConPuntuacionProhibida(codigo: string, nombreDeArchivo: string): string[] {
  return textosDelCodigo(codigo, nombreDeArchivo).filter((texto) => PUNTUACION_PROHIBIDA.test(texto))
}

/**
 * Todos los textos del código (cadenas, plantillas con las expresiones marcadas y texto de JSX), con los espacios normalizados.
 * Sirve a las pruebas que vigilan lo que lee una persona (T372 puntuación, T506 tratamiento de usted).
 */
export function textosDelCodigo(codigo: string, nombreDeArchivo: string): string[] {
  const archivo = ts.createSourceFile(nombreDeArchivo, codigo, ts.ScriptTarget.Latest, true, ts.ScriptKind.TSX)
  const encontrados: string[] = []

  const revisar = (texto: string): void => {
    const limpio = texto.replace(/\s+/g, ' ').trim()
    if (limpio !== '') encontrados.push(limpio)
  }

  const visitar = (nodo: ts.Node): void => {
    // Las rutas de importación y los tipos literales no se muestran a nadie.
    if (ts.isImportDeclaration(nodo) || ts.isExportDeclaration(nodo) || ts.isLiteralTypeNode(nodo)) return

    if (ts.isStringLiteral(nodo) || ts.isNoSubstitutionTemplateLiteral(nodo)) {
      revisar(nodo.text)
    } else if (ts.isTemplateExpression(nodo)) {
      revisar(nodo.head.text + nodo.templateSpans.map((tramo) => MARCA_DE_EXPRESION + tramo.literal.text).join(''))
      nodo.templateSpans.forEach((tramo) => visitar(tramo.expression))
      return
    } else if (ts.isJsxText(nodo)) {
      revisar(nodo.text)
    }

    ts.forEachChild(nodo, visitar)
  }

  visitar(archivo)
  return encontrados
}
