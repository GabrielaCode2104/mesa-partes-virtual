import { describe, expect, it } from 'vitest'
import { formatearCosto, formatearPlazo, textoDeLaCondicion } from './formatos'

describe('formatos de los trámites (T232)', () => {
  it('el costo se muestra en soles con sus dos decimales tal como llega', () => {
    expect(formatearCosto('15.00')).toBe('S/ 15.00')
    expect(formatearCosto('0.50')).toBe('S/ 0.50')
    expect(formatearCosto('1234.50')).toBe('S/ 1234.50')
  })

  it('un costo cero se muestra como Gratuito', () => {
    expect(formatearCosto('0.00')).toBe('Gratuito')
    expect(formatearCosto('0')).toBe('Gratuito')
  })

  it('el plazo usa el singular para un día', () => {
    expect(formatearPlazo(1)).toBe('1 día hábil')
    expect(formatearPlazo(3)).toBe('3 días hábiles')
  })

  it('solo la condición del apoderado tiene texto', () => {
    expect(textoDeLaCondicion('representante_no_padre_madre')).toBe('Solo si presenta un apoderado')
    expect(textoDeLaCondicion('siempre')).toBe('')
  })
})
