import { describe, expect, it } from 'vitest'
import { sinNulos } from './sinNulos'

describe('sinNulos (T396)', () => {
  it('quita las propiedades en null a cualquier nivel y dentro de las listas', () => {
    const real = { resumen: null, total: 1, elementos: [{ id: 'a', indicacion: null, venceEn: '2026-12-07T22:00:00Z', anidado: { x: null, y: 2 } }] }

    expect(sinNulos(real)).toEqual({ total: 1, elementos: [{ id: 'a', venceEn: '2026-12-07T22:00:00Z', anidado: { y: 2 } }] })
    expect('resumen' in sinNulos(real)).toBe(false)
  })

  it('conserva los valores falsos que no son null y los elementos null de una lista', () => {
    expect(sinNulos({ a: 0, b: false, c: '', d: [null, 1] })).toEqual({ a: 0, b: false, c: '', d: [null, 1] })
  })

  it('deja intactos los valores simples', () => {
    expect(sinNulos(5)).toBe(5)
    expect(sinNulos('texto')).toBe('texto')
    expect(sinNulos(null)).toBeNull()
  })
})
