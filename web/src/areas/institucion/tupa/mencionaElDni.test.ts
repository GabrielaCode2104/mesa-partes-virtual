import { describe, expect, it } from 'vitest'
import { mencionaElDni } from './mencionaElDni'

/** Misma regla que el detector del dominio (FR-271, D.Leg. 1246): la advertencia del editor aparece mientras se escribe. */
describe('mencionaElDni (T233)', () => {
  it.each([
    'Copia del DNI del estudiante',
    'copia del dni del padre',
    'DNI',
    'Adjuntar D.N.I. vigente',
    'd.n.i del apoderado',
    'Documento Nacional de Identidad del solicitante',
    'documento   nacional de identidad',
    'Fotocopia de su (DNI) por ambos lados',
    'Número de DNI:',
  ])('«%s» menciona el DNI', (texto) => {
    expect(mencionaElDni(texto)).toBe(true)
  })

  it.each([
    'Partida de nacimiento del estudiante',
    'Carta poder simple',
    'Declaro que los datos son ciertos.',
    'Documento de identidad del estudiante',
    'Fundnicio',
    'Candnidato',
    '',
    '   ',
  ])('«%s» no menciona el DNI', (texto) => {
    expect(mencionaElDni(texto)).toBe(false)
  })

  it('un texto indefinido no menciona el DNI', () => {
    expect(mencionaElDni(undefined)).toBe(false)
  })
})
