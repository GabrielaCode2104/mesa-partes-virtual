import { describe, expect, it } from 'vitest'
import { COLOR_DE_FONDO, contrasteSuficiente, razonDeContraste } from './contraste'

describe('razonDeContraste', () => {
  it('el blanco sobre el negro tiene la razón máxima de 21', () => {
    expect(razonDeContraste('#ffffff', '#000000')).toBeCloseTo(21, 1)
  })

  it('un color contra sí mismo tiene razón 1', () => {
    expect(razonDeContraste('#1f4e79', '#1f4e79')).toBeCloseTo(1, 5)
  })

  it('no depende del orden ni de las mayúsculas', () => {
    expect(razonDeContraste('#1F4E79', COLOR_DE_FONDO)).toBeCloseTo(razonDeContraste(COLOR_DE_FONDO, '#1f4e79'), 8)
  })
})

describe('contrasteSuficiente (WCAG AA para texto, 4,5:1, sobre el pergamino de RNF-14)', () => {
  it.each(['#1f4e79', '#2f4a3a', '#7a2e22', '#5b3a6e'])('el acento %s es suficiente', (color) => {
    expect(contrasteSuficiente(color)).toBe(true)
  })

  it.each(['#ffffff', '#f3ebdd', '#e6d7b8', '#a8823f'])('el color claro %s no es suficiente', (color) => {
    expect(contrasteSuficiente(color)).toBe(false)
  })
})
