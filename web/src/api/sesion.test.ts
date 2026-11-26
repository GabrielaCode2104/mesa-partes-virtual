import { describe, expect, it } from 'vitest'
import type { components } from './esquema'
import { destinoTrasSesion } from './sesion'

type SesionActual = components['schemas']['SesionActual']

describe('destinoTrasSesion', () => {
  it.each<[SesionActual, string]>([
    [{ estado: 'pendiente_segundo_factor', roles: ['administrado'] }, '/ingresar/verificacion'],
    [{ estado: 'pendiente_configurar_segundo_factor', roles: ['mesa_partes'] }, '/seguridad/segundo-factor'],
    [{ estado: 'activa', roles: ['administrado'] }, '/casilla'],
    [{ estado: 'activa', roles: ['administrado', 'director'] }, '/institucion'],
    [{ estado: 'activa', roles: ['responsable_area'] }, '/institucion'],
    [{ estado: 'activa', roles: ['administrador_institucion'] }, '/institucion'],
    [{ estado: 'activa', roles: ['superadministrador'] }, '/plataforma'],
  ])('la sesión %j lleva a %s', (sesion, destino) => {
    expect(destinoTrasSesion(sesion)).toBe(destino)
  })
})
