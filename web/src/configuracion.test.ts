import { describe, expect, it } from 'vitest'
import { DOMINIO_BASE, DOMINIO_BASE_PREDETERMINADO, leerDominioBase } from './configuracion'

describe('leerDominioBase', () => {
  it('sin valor configurado usa el dominio de producción', () => {
    expect(leerDominioBase(undefined)).toBe(DOMINIO_BASE_PREDETERMINADO)
    expect(leerDominioBase('')).toBe(DOMINIO_BASE_PREDETERMINADO)
    expect(leerDominioBase('   ')).toBe(DOMINIO_BASE_PREDETERMINADO)
  })

  it('usa el dominio configurado, sin espacios y en minúsculas', () => {
    expect(leerDominioBase(' MPV.localhost ')).toBe('mpv.localhost')
    expect(leerDominioBase('ejemplo.pe')).toBe('ejemplo.pe')
  })

  it.each(['https://ejemplo.pe', 'ejemplo.pe/ruta', 'ejemplo pe', 'ejemplo.pe:8080', 'javascript:alert(1)', '-ejemplo.pe', 'a'])(
    'ignora el valor no válido %j (solo se admite un nombre de dominio) para no armar direcciones arbitrarias',
    (valor) => {
      expect(leerDominioBase(valor)).toBe(DOMINIO_BASE_PREDETERMINADO)
    },
  )

  it('el dominio de producción es mesadepartesvirtual.win', () => {
    expect(DOMINIO_BASE_PREDETERMINADO).toBe('mesadepartesvirtual.win')
    expect(DOMINIO_BASE).toBe('mesadepartesvirtual.win')
  })
})
