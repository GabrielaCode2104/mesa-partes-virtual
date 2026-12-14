import { readFileSync } from 'node:fs'
import { relative, resolve, sep } from 'node:path'
import ts from 'typescript'
import { describe, expect, it } from 'vitest'
import { archivosDeProduccion } from './detectorDePuntuacion'

/*
 * T502 (FR-325, RNF-32, RNF-31 regla 8): las acciones que cambian un estado o descargan son botones, no enlaces subrayados;
 * cada pantalla tiene como máximo un botón primario a la vez; y las etiquetas llevan verbo y objeto en usted
 * («Notificar al administrado», no «Notificar»). Si esta prueba falla, use `Boton` (con `asChild` si navega) y
 * `EnlaceDeNavegacion` solo para navegar sin cambiar nada.
 */

const RAIZ_DE_LA_SPA = resolve(process.cwd(), 'src')

/** Verbos que, al abrir el texto de un enlace, indican una acción y no una navegación. */
const VERBOS_DE_ACCION = /^(Abrir|Notificar|Revisar|Dar visto bueno|Firmar|Ver la constancia|Ver la notificación|Descargar|Adjuntar|Seleccionar)\b/

function rutaRelativa(ruta: string): string {
  return relative(RAIZ_DE_LA_SPA, ruta).split(sep).join('/')
}

function leer(ruta: string): ts.SourceFile {
  return ts.createSourceFile(ruta, readFileSync(ruta, 'utf8'), ts.ScriptTarget.Latest, true, ts.ScriptKind.TSX)
}

/** Constantes de cadena del archivo (por ejemplo `ENLACE_SECUNDARIO`), para resolver `className={ENLACE_SECUNDARIO}`. */
function constantesDeCadena(archivo: ts.SourceFile): Map<string, string> {
  const constantes = new Map<string, string>()
  archivo.forEachChild((nodo) => {
    if (!ts.isVariableStatement(nodo)) return
    for (const declaracion of nodo.declarationList.declarations) {
      if (ts.isIdentifier(declaracion.name) && declaracion.initializer !== undefined && ts.isStringLiteralLike(declaracion.initializer)) {
        constantes.set(declaracion.name.text, declaracion.initializer.text)
      }
    }
  })
  return constantes
}

function atributos(nombre: ts.JsxOpeningLikeElement): ts.JsxAttribute[] {
  return nombre.attributes.properties.filter(ts.isJsxAttribute)
}

function nombreDelElemento(elemento: ts.JsxOpeningLikeElement): string {
  return elemento.tagName.getText()
}

function clasesDe(elemento: ts.JsxOpeningLikeElement, constantes: Map<string, string>): string[] {
  const clase = atributos(elemento).find((a) => a.name.getText() === 'className')
  if (clase?.initializer === undefined) return []
  const texto = clase.initializer
  const fuente = texto.getText()
  const sustituido = fuente.replace(/\b[A-Z][A-Z0-9_]+\b/g, (nombre) => constantes.get(nombre) ?? nombre)
  return sustituido.split(/[\s"'`{}]+/).filter((c) => c !== '')
}

function textoVisible(elemento: ts.JsxElement): string {
  return elemento.children
    .filter(ts.isJsxText)
    .map((t) => t.text)
    .join(' ')
    .replace(/\s+/g, ' ')
    .trim()
}

/** Enlaces o etiquetas con subrayado cuyo texto es una acción. */
function enlacesDeAccionSubrayados(ruta: string): string[] {
  const archivo = leer(ruta)
  const constantes = constantesDeCadena(archivo)
  const encontrados: string[] = []
  const visitar = (nodo: ts.Node): void => {
    if (ts.isJsxElement(nodo) && ['Link', 'a', 'label'].includes(nombreDelElemento(nodo.openingElement))) {
      const clases = clasesDe(nodo.openingElement, constantes)
      const subrayado = clases.includes('underline') || clases.includes('hover:underline')
      const texto = textoVisible(nodo)
      if (subrayado && VERBOS_DE_ACCION.test(texto)) encontrados.push(`${rutaRelativa(ruta)} → ${texto}`)
    }
    ts.forEachChild(nodo, visitar)
  }
  visitar(archivo)
  return encontrados
}

function esPrimario(elemento: ts.JsxOpeningLikeElement): boolean {
  if (nombreDelElemento(elemento) !== 'Boton') return false
  const variante = atributos(elemento).find((a) => a.name.getText() === 'variante')
  return variante === undefined || variante.initializer?.getText() === '"principal"'
}

/** Cuenta los botones primarios que pueden verse a la vez: de dos ramas de un condicional cuenta la mayor. */
function primariosVisibles(nodo: ts.Node): number {
  if (ts.isConditionalExpression(nodo)) {
    return primariosVisibles(nodo.condition) + Math.max(primariosVisibles(nodo.whenTrue), primariosVisibles(nodo.whenFalse))
  }
  let cuenta = 0
  if (ts.isJsxSelfClosingElement(nodo) && esPrimario(nodo)) cuenta += 1
  if (ts.isJsxOpeningElement(nodo) && esPrimario(nodo)) cuenta += 1
  // Un botón dentro de una función anidada (un `.map` por fila, un manejador) no se cuenta: es otro componente o se repite.
  ts.forEachChild(nodo, (hijo) => {
    if (!ts.isArrowFunction(hijo) && !ts.isFunctionExpression(hijo)) cuenta += primariosVisibles(hijo)
  })
  return cuenta
}

/** Retornos propios de la función (no los de funciones anidadas): cada uno es una vista alternativa de la pantalla. */
function retornosPropios(nodo: ts.Node, retornos: ts.ReturnStatement[] = []): ts.ReturnStatement[] {
  ts.forEachChild(nodo, (hijo) => {
    if (ts.isFunctionLike(hijo)) return
    if (ts.isReturnStatement(hijo)) retornos.push(hijo)
    retornosPropios(hijo, retornos)
  })
  return retornos
}

function pantallasConDemasiadosPrimarios(ruta: string): string[] {
  const archivo = leer(ruta)
  const excedidas: string[] = []
  archivo.forEachChild((nodo) => {
    if (ts.isFunctionDeclaration(nodo) && nodo.name !== undefined && /^Pantalla/.test(nodo.name.text)) {
      const cuenta = Math.max(0, ...retornosPropios(nodo).map(primariosVisibles))
      if (cuenta > 1) excedidas.push(`${rutaRelativa(ruta)} → ${nodo.name.text} tiene ${String(cuenta)} botones primarios`)
    }
  })
  return excedidas
}

/** Botones cuya etiqueta visible es un verbo suelto, sin objeto. */
function botonesConEtiquetaIncompleta(ruta: string): string[] {
  const archivo = leer(ruta)
  const encontrados: string[] = []
  const visitar = (nodo: ts.Node): void => {
    if (ts.isJsxElement(nodo) && nombreDelElemento(nodo.openingElement) === 'Boton') {
      // Con `asChild` el texto vive en el enlace o la etiqueta hija.
      const hijo = nodo.children.find(ts.isJsxElement)
      const texto = hijo === undefined ? textoVisible(nodo) : textoVisible(hijo)
      if (/^(Abrir|Notificar|Revisar|Firmar|Descargar|Adjuntar|Seleccionar|Enviar|Guardar)$/.test(texto)) {
        encontrados.push(`${rutaRelativa(ruta)} → ${texto}`)
      }
    }
    ts.forEachChild(nodo, visitar)
  }
  visitar(archivo)
  return encontrados
}

describe('botones de las pantallas (T502, FR-325)', () => {
  const archivos = archivosDeProduccion(RAIZ_DE_LA_SPA).filter((r) => r.endsWith('.tsx'))

  it('el barrido ve las pantallas de acción', () => {
    expect(archivos.map(rutaRelativa)).toContain('areas/personal/bandejas/PantallaDeBandeja.tsx')
  })

  it('ningún enlace subrayado cambia un estado o descarga', () => {
    expect(archivos.flatMap(enlacesDeAccionSubrayados)).toEqual([])
  })

  it('cada pantalla tiene como máximo un botón primario', () => {
    expect(archivos.flatMap(pantallasConDemasiadosPrimarios)).toEqual([])
  })

  it('las etiquetas de los botones llevan verbo y objeto', () => {
    expect(archivos.flatMap(botonesConEtiquetaIncompleta)).toEqual([])
  })
})
