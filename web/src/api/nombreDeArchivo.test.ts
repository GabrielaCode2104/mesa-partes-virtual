import { describe, expect, it } from 'vitest'
import { acortarNombreDeArchivo, LARGO_MAXIMO_DEL_NOMBRE } from './nombreDeArchivo'

/* T375 (RNF-29 d, observación 13): un nombre de archivo largo se acorta en el medio con puntos suspensivos y conserva la extensión. */

describe('acortarNombreDeArchivo', () => {
  it('el largo máximo es de 20 caracteres', () => {
    expect(LARGO_MAXIMO_DEL_NOMBRE).toBe(20)
  })

  it('un nombre corto queda igual', () => {
    expect(acortarNombreDeArchivo('solicitud.pdf')).toBe('solicitud.pdf')
  })

  it('un nombre de exactamente el largo máximo queda igual', () => {
    const nombre = 'partida-de-nacim.pdf'
    expect(nombre).toHaveLength(LARGO_MAXIMO_DEL_NOMBRE)
    expect(acortarNombreDeArchivo(nombre)).toBe(nombre)
  })

  it('un nombre largo se acorta antes de la extensión y la conserva', () => {
    expect(acortarNombreDeArchivo('partida-de-nacimiento-del-estudiante.pdf')).toBe('partida-de-naci….pdf')
  })

  it('el resultado nunca pasa del largo máximo', () => {
    for (const nombre of ['a'.repeat(80) + '.jpg', 'b'.repeat(21) + '.png', 'documento-escaneado-final-version-2.pdf']) {
      expect(acortarNombreDeArchivo(nombre).length).toBeLessThanOrEqual(LARGO_MAXIMO_DEL_NOMBRE)
    }
  })

  it('conserva las mayúsculas de la extensión', () => {
    expect(acortarNombreDeArchivo('fotografia-del-documento-de-identidad.JPEG')).toBe('fotografia-del….JPEG')
  })

  it('un nombre largo sin extensión se acorta al final', () => {
    expect(acortarNombreDeArchivo('documento-muy-largo-sin-extension')).toBe('documento-muy-largo…')
  })

  it('un nombre que empieza con punto no se toma como extensión', () => {
    expect(acortarNombreDeArchivo('.configuracion-oculta-muy-larga')).toBe('.configuracion-ocul…')
  })

  it('no parte las letras con tilde ni la eñe', () => {
    expect(acortarNombreDeArchivo('ñandú-ñandú-ñandú-ñandú.pdf')).toBe('ñandú-ñandú-ñan….pdf')
  })

  it('con un nombre vacío devuelve un texto vacío', () => {
    expect(acortarNombreDeArchivo('')).toBe('')
  })

  it('acepta otro largo máximo', () => {
    expect(acortarNombreDeArchivo('partida-de-nacimiento.pdf', 12)).toBe('partida….pdf')
  })
})
