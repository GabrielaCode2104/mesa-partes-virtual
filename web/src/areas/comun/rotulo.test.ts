import { describe, expect, it } from 'vitest'
import { rotuloDelCatalogo } from './rotulo'

/** T235 (FR-274, R-220): el catálogo es uno solo y su rótulo depende del tipo de la institución. */
describe('rotuloDelCatalogo', () => {
  it('una institución pública usa TUPA', () => {
    expect(rotuloDelCatalogo('publica')).toBe('TUPA')
  })

  it('una institución privada usa Tarifario', () => {
    expect(rotuloDelCatalogo('privada')).toBe('Tarifario')
  })

  it('mientras no se conoce el tipo usa TUPA, el rótulo por defecto', () => {
    expect(rotuloDelCatalogo(undefined)).toBe('TUPA')
  })
})
