import { afterEach, describe, expect, it } from 'vitest'
import {
  borrarInvitacionPendiente,
  guardarInvitacionPendiente,
  leerInvitacionPendiente,
  VIGENCIA_DE_LA_INVITACION_PENDIENTE_MS,
} from './invitacionPendiente'

afterEach(() => {
  window.sessionStorage.clear()
  window.localStorage.clear()
})

const AHORA = 1_800_000_000_000

/** T160 (P076, FR-048, RNF-12): el token de una invitación para una cuenta existente se guarda solo de forma temporal. */
describe('invitación pendiente', () => {
  it('guarda el token en sessionStorage y lo devuelve mientras no venza', () => {
    guardarInvitacionPendiente('abc123', AHORA)

    expect(leerInvitacionPendiente(AHORA + 1000)).toBe('abc123')
    expect(window.sessionStorage.length).toBe(1)
  })

  it('nunca lo guarda en localStorage ni lo deja en la dirección', () => {
    guardarInvitacionPendiente('abc123', AHORA)

    expect(window.localStorage.length).toBe(0)
    expect(window.location.href).not.toContain('abc123')
  })

  it('vence a los 30 minutos: deja de devolverlo y lo borra', () => {
    guardarInvitacionPendiente('abc123', AHORA)

    expect(VIGENCIA_DE_LA_INVITACION_PENDIENTE_MS).toBe(30 * 60 * 1000)
    expect(leerInvitacionPendiente(AHORA + VIGENCIA_DE_LA_INVITACION_PENDIENTE_MS - 1)).toBe('abc123')
    expect(leerInvitacionPendiente(AHORA + VIGENCIA_DE_LA_INVITACION_PENDIENTE_MS)).toBeNull()
    expect(window.sessionStorage.length).toBe(0)
  })

  it('guardar el mismo token otra vez no extiende su vigencia', () => {
    guardarInvitacionPendiente('abc123', AHORA)
    guardarInvitacionPendiente('abc123', AHORA + VIGENCIA_DE_LA_INVITACION_PENDIENTE_MS - 1000)

    expect(leerInvitacionPendiente(AHORA + VIGENCIA_DE_LA_INVITACION_PENDIENTE_MS)).toBeNull()
  })

  it('un token distinto reemplaza al guardado y empieza una vigencia nueva', () => {
    guardarInvitacionPendiente('viejo', AHORA)
    guardarInvitacionPendiente('nuevo', AHORA + 5000)

    expect(leerInvitacionPendiente(AHORA + 6000)).toBe('nuevo')
    expect(window.sessionStorage.length).toBe(1)
  })

  it('borrar lo quita y leer devuelve nulo', () => {
    guardarInvitacionPendiente('abc123', AHORA)

    borrarInvitacionPendiente()

    expect(leerInvitacionPendiente(AHORA)).toBeNull()
    expect(window.sessionStorage.length).toBe(0)
  })

  it('sin nada guardado devuelve nulo', () => {
    expect(leerInvitacionPendiente(AHORA)).toBeNull()
  })

  it.each(['no es json', '{"token":5,"vence":1}', '{"token":"abc"}', '[]', 'null'])('un valor dañado (%s) se descarta y se borra', (valor) => {
    guardarInvitacionPendiente('abc123', AHORA)
    const clave = window.sessionStorage.key(0)!
    window.sessionStorage.setItem(clave, valor)

    expect(leerInvitacionPendiente(AHORA)).toBeNull()
    expect(window.sessionStorage.length).toBe(0)
  })

  it('no guarda un token vacío ni más largo que el máximo de la API', () => {
    guardarInvitacionPendiente('', AHORA)
    guardarInvitacionPendiente('x'.repeat(1025), AHORA)

    expect(window.sessionStorage.length).toBe(0)
  })

  it('si el navegador no deja usar sessionStorage no falla', () => {
    const roto = {
      getItem: () => {
        throw new Error('bloqueado')
      },
      setItem: () => {
        throw new Error('bloqueado')
      },
      removeItem: () => {
        throw new Error('bloqueado')
      },
    }

    expect(() => guardarInvitacionPendiente('abc123', AHORA, roto)).not.toThrow()
    expect(leerInvitacionPendiente(AHORA, roto)).toBeNull()
    expect(() => borrarInvitacionPendiente(roto)).not.toThrow()
  })
})
