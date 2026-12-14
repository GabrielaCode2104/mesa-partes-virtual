import { describe, expect, it } from 'vitest'
import { NOMBRES_RESERVADOS, textoDeNombresReservados } from './nombresReservados'

/** T476 (FR-002, R-232): la ayuda del subdominio se arma con la misma lista que usa el servidor, sin copiarla a mano. */
describe('nombresReservados', () => {
  it('trae los mismos nombres que Subdominio.NombresReservados, incluido correo', () => {
    expect(NOMBRES_RESERVADOS).toEqual(['www', 'api', 'admin', 'app', 'mail', 'static', 'status', 'correo'])
  })

  it('la ayuda nombra cada nombre reservado, separado por comas y con «ni» antes del último', () => {
    expect(textoDeNombresReservados()).toBe('No se puede usar www, api, admin, app, mail, static, status ni correo.')
  })

  it('la ayuda menciona todos los nombres de la lista, de modo que agregar uno lo agrega al texto', () => {
    for (const nombre of NOMBRES_RESERVADOS) {
      expect(textoDeNombresReservados()).toMatch(new RegExp(`\\b${nombre}\\b`))
    }
  })
})
