import { afterEach, describe, expect, it } from 'vitest'
import type { components } from './esquema'
import { guardarInvitacionPendiente } from './invitacionPendiente'
import { destinoTrasSesion } from './sesion'

type SesionActual = components['schemas']['SesionActual']

describe('destinoTrasSesion', () => {
  it.each<[SesionActual, string]>([
    [{ estado: 'pendiente_segundo_factor', roles: ['administrado'] }, '/ingresar/verificacion'],
    [{ estado: 'pendiente_configurar_segundo_factor', roles: ['mesa_partes'] }, '/seguridad/segundo-factor'],
    [{ estado: 'activa', roles: ['administrado'] }, '/casilla'],
    // T169 (escenario 16): solo el administrador de la institución entra al panel; el resto del personal, a su bienvenida.
    [{ estado: 'activa', roles: ['administrado', 'director'] }, '/institucion/bienvenida'],
    [{ estado: 'activa', roles: ['responsable_area'] }, '/institucion/bienvenida'],
    [{ estado: 'activa', roles: ['mesa_partes'] }, '/institucion/bienvenida'],
    [{ estado: 'activa', roles: ['administrador_institucion'] }, '/institucion'],
    [{ estado: 'activa', roles: ['administrado', 'administrador_institucion'] }, '/institucion'],
    [{ estado: 'activa', roles: ['superadministrador'] }, '/plataforma'],
  ])('la sesión %j lleva a %s', (sesion, destino) => {
    expect(destinoTrasSesion(sesion)).toBe(destino)
  })

  describe('con una invitación pendiente (T160)', () => {
    afterEach(() => window.sessionStorage.clear())

    it('una sesión activa vuelve a la activación de la invitación, sea cual sea su rol', () => {
      guardarInvitacionPendiente('abc123')

      expect(destinoTrasSesion({ estado: 'activa', roles: ['administrado'] })).toBe('/invitacion')
      expect(destinoTrasSesion({ estado: 'activa', roles: ['director'] })).toBe('/invitacion')
    })

    it('mientras falta el segundo factor sigue el camino del segundo factor y no pierde la invitación', () => {
      guardarInvitacionPendiente('abc123')

      expect(destinoTrasSesion({ estado: 'pendiente_segundo_factor', roles: ['administrado'] })).toBe('/ingresar/verificacion')
      expect(destinoTrasSesion({ estado: 'pendiente_configurar_segundo_factor', roles: ['administrado'] })).toBe('/seguridad/segundo-factor')
      expect(window.sessionStorage.length).toBe(1)
    })
  })
})
