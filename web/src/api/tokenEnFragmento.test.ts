import { afterEach, describe, expect, it, vi } from 'vitest'
import { leerTokenDelFragmento, type EntornoDelNavegador } from './tokenEnFragmento'

function crearEntorno(hash: string, pathname = '/invitacion', search = '') {
  const reemplazar = vi.fn<History['replaceState']>()
  const entorno: EntornoDelNavegador = {
    location: { hash, pathname, search },
    history: { replaceState: reemplazar, state: { clave: 'estado' } },
  }
  return { entorno, reemplazar }
}

afterEach(() => {
  window.history.replaceState(null, '', '/')
  window.localStorage.clear()
  window.sessionStorage.clear()
})

describe('leerTokenDelFragmento', () => {
  it('lee el token del fragmento y borra el fragmento sin agregar una entrada al historial', () => {
    const { entorno, reemplazar } = crearEntorno('#token=abc123DEF_-xyz')

    expect(leerTokenDelFragmento(entorno)).toBe('abc123DEF_-xyz')
    expect(reemplazar).toHaveBeenCalledExactlyOnceWith({ clave: 'estado' }, '', '/invitacion')
  })

  it('conserva la consulta de la dirección al borrar el fragmento', () => {
    const { entorno, reemplazar } = crearEntorno('#token=abc', '/restablecer-contrasena', '?origen=correo')

    leerTokenDelFragmento(entorno)

    expect(reemplazar).toHaveBeenCalledWith(expect.anything(), '', '/restablecer-contrasena?origen=correo')
  })

  it.each(['', '#', '#otro=1', '#tokens=abc'])('sin parámetro token (%j) devuelve null y no toca el historial', (hash) => {
    const { entorno, reemplazar } = crearEntorno(hash)

    expect(leerTokenDelFragmento(entorno)).toBeNull()
    expect(reemplazar).not.toHaveBeenCalled()
  })

  it('un token vacío o demasiado largo se descarta, pero el fragmento igual se borra', () => {
    const vacio = crearEntorno('#token=')
    expect(leerTokenDelFragmento(vacio.entorno)).toBeNull()
    expect(vacio.reemplazar).toHaveBeenCalledOnce()

    const largo = crearEntorno(`#token=${'a'.repeat(1025)}`)
    expect(leerTokenDelFragmento(largo.entorno)).toBeNull()
    expect(largo.reemplazar).toHaveBeenCalledOnce()
  })

  it('con el navegador real: entrega el token una sola vez y deja la barra de direcciones sin fragmento', () => {
    window.history.replaceState(null, '', '/invitacion#token=tokenDePrueba123')

    expect(leerTokenDelFragmento()).toBe('tokenDePrueba123')
    expect(window.location.hash).toBe('')
    expect(window.location.pathname).toBe('/invitacion')
    expect(leerTokenDelFragmento()).toBeNull()
  })

  it('no guarda el token en ningún almacenamiento del navegador', () => {
    window.history.replaceState(null, '', '/invitacion#token=tokenDePrueba123')

    leerTokenDelFragmento()

    for (const almacen of [window.localStorage, window.sessionStorage]) {
      for (let i = 0; i < almacen.length; i++) {
        const clave = almacen.key(i) ?? ''
        expect(clave + (almacen.getItem(clave) ?? '')).not.toContain('tokenDePrueba123')
      }
    }
    expect(document.cookie).not.toContain('tokenDePrueba123')
  })
})
