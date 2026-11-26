import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import type { RouteObject } from 'react-router'
import { describe, expect, it } from 'vitest'
import type { Acceso } from './areas'
import { crearRutas } from './rutas'

/*
 * Los enlaces que el backend envía por correo (`ConstructorDeEnlaces`) deben abrir una pantalla de la SPA en el
 * subdominio al que apuntan. Esta prueba lee las rutas directamente del código del backend y comprueba que existan en
 * el enrutador de cada acceso (`admin` y las instituciones), para que no vuelva a pasar que un enlace llegue a
 * «No encontramos esta página» (la invitación de un superadministrador no tenía ruta en `admin`).
 */

const FUENTE_DE_LOS_ENLACES = resolve(process.cwd(), '../src/MesaPartes.Application/Mensajeria/ConstructorDeEnlaces.cs')

/** Rutas de enlace cuya pantalla todavía no existe, con la tarea que la implementa. Al implementarla se quita de aquí. */
const PENDIENTES: Readonly<Record<string, string>> = {
  '/restablecer-contrasena': 'T115',
}

const ACCESOS: readonly Acceso[] = ['plataforma', 'institucion']

function rutasDelBackend(): string[] {
  const codigo = readFileSync(FUENTE_DE_LOS_ENLACES, 'utf8')
  return [...codigo.matchAll(/Construir\(\s*subdominio,\s*"(\/[a-z0-9\-/]+)"/g)].map((coincidencia) => coincidencia[1] as string)
}

function rutasDeLaSpa(acceso: Acceso): string[] {
  const rutas: string[] = []
  const recorrer = (nodos: RouteObject[]) => {
    for (const nodo of nodos) {
      if (nodo.path !== undefined) rutas.push(nodo.path)
      if (nodo.children !== undefined) recorrer(nodo.children)
    }
  }
  recorrer(crearRutas(acceso))
  return rutas
}

describe('rutas de los enlaces que genera el backend', () => {
  it('se leen del código del backend: la invitación y el restablecimiento de contraseña', () => {
    expect(rutasDelBackend().sort()).toEqual(['/invitacion', '/restablecer-contrasena'])
  })

  const combinaciones = rutasDelBackend().flatMap((ruta) => ACCESOS.map((acceso) => [ruta, acceso] as const))

  it.each(combinaciones)('el enlace %s existe en el enrutador del acceso %s', (ruta, acceso) => {
    const pendiente = PENDIENTES[ruta]
    const existe = rutasDeLaSpa(acceso).includes(ruta)

    if (pendiente === undefined) {
      expect(existe, `La SPA no tiene la ruta ${ruta} en el acceso ${acceso}: el enlace del correo mostraría «No encontramos esta página».`).toBe(true)
    } else {
      // Pendiente de una tarea: cuando se implemente hay que quitarla de PENDIENTES para que quede protegida.
      expect(existe, `La ruta ${ruta} ya existe: quítela de PENDIENTES (estaba pendiente de ${pendiente}).`).toBe(false)
    }
  })
})
