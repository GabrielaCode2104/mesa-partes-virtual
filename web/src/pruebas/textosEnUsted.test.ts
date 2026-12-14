import { readFileSync } from 'node:fs'
import { relative, resolve, sep } from 'node:path'
import { describe, expect, it } from 'vitest'
import { archivosDeProduccion, textosDelCodigo } from './detectorDePuntuacion'

/*
 * T506 (FR-319, FR-251, RNF-29): todos los textos de la web tratan de usted y ninguno habla de «confirmar la recepción» de una
 * notificación, porque la persona no confirma nada y dispone de cinco días hábiles para abrirla. Si esta prueba falla,
 * reescriba el texto en usted («Suba», «Puede», «Tiene») y sin contradecir la regla de la notificación.
 */

const RAIZ_DE_LA_SPA = resolve(process.cwd(), 'src')

/** Formas de tuteo que no deben aparecer en un texto visible. */
const TUTEO = /\b(tu|tus|tuyo|tuya|puedes|tienes|debes|necesitas|quieres|sube|subes)\b/i

const CONFIRMAR_LA_RECEPCION = /confirmar\s+la\s+recepci[oó]n/i

function rutaRelativa(ruta: string): string {
  return relative(RAIZ_DE_LA_SPA, ruta).split(sep).join('/')
}

/** Un texto para una persona tiene letras y espacios o empieza con mayúscula; una clase CSS o un identificador no. */
function esTextoParaUnaPersona(texto: string): boolean {
  return /\s/.test(texto) || /^[A-ZÁÉÍÓÚÑ]/.test(texto)
}

function textosVisibles(): { archivo: string; texto: string }[] {
  return archivosDeProduccion(RAIZ_DE_LA_SPA).flatMap((ruta) =>
    textosDelCodigo(readFileSync(ruta, 'utf8'), ruta)
      .filter(esTextoParaUnaPersona)
      .map((texto) => ({ archivo: rutaRelativa(ruta), texto })),
  )
}

describe('textos de la web en usted (T506, FR-319)', () => {
  it('el detector reconoce el tuteo y deja pasar el usted', () => {
    expect(TUTEO.test('Puedes subir tu archivo')).toBe(true)
    expect(TUTEO.test('Sube el archivo')).toBe(true)
    expect(TUTEO.test('Puede subir su archivo')).toBe(false)
    expect(TUTEO.test('Suba el archivo. Tiene cinco días hábiles')).toBe(false)
  })

  it('ningún texto de web/src tutea', () => {
    const infractores = textosVisibles()
      .filter(({ texto }) => TUTEO.test(texto))
      .map(({ archivo, texto }) => `${archivo} → ${texto}`)

    expect(infractores).toEqual([])
  })

  it('ningún texto dice «confirmar la recepción»', () => {
    const infractores = textosVisibles()
      .filter(({ texto }) => CONFIRMAR_LA_RECEPCION.test(texto))
      .map(({ archivo, texto }) => `${archivo} → ${texto}`)

    expect(infractores).toEqual([])
  })
})
