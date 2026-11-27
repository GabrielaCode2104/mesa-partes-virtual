import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import { RouterProvider } from 'react-router'
import { describe, expect, it, vi } from 'vitest'
import { crearClienteDeApi } from '../api/cliente'
import { enlaceDisponible, RUTAS, RUTAS_PENDIENTES } from './areas'
import { crearEnrutadorEnMemoria } from './rutas'

/*
 * Los enlaces a pantallas que todavía no existen (registro, olvidé mi contraseña, casilla y mi cuenta) no se muestran: llevarían
 * a «No encontramos esta página» o a un marcador. Cada ruta pendiente se anota en `RUTAS_PENDIENTES` con la tarea que la
 * implementa. Al implementar la pantalla, esta prueba falla hasta que la ruta se quite de la lista, y con ello los enlaces
 * vuelven a mostrarse.
 */

const INSTITUCION = { nombre: 'Colegio Los Andes', tipo: 'privada', subdominio: 'losandes', colorInstitucional: '#1F4E79' }

function mostrar(ruta: string) {
  const cliente = crearClienteDeApi({
    baseUrl: 'http://institucion.prueba/api',
    fetch: vi.fn<typeof fetch>(async () => Response.json(INSTITUCION)),
  })
  const consultas = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={consultas}>
      <RouterProvider router={crearEnrutadorEnMemoria('institucion', ruta, cliente)} />
    </QueryClientProvider>,
  )
}

describe('rutas pendientes', () => {
  it('anotan la tarea que implementa cada pantalla', () => {
    // T098 implementó el registro y la casilla: ya no están pendientes y sus enlaces se muestran.
    expect(RUTAS_PENDIENTES).toEqual({
      [RUTAS.administrado.olvideContrasena]: 'T115',
      [RUTAS.administrado.cuenta]: 'T115',
    })
  })

  it('un enlace solo se muestra si su pantalla existe', () => {
    expect(enlaceDisponible(RUTAS.administrado.olvideContrasena)).toBe(false)
    expect(enlaceDisponible(RUTAS.administrado.cuenta)).toBe(false)
    expect(enlaceDisponible(RUTAS.administrado.registro)).toBe(true)
    expect(enlaceDisponible(RUTAS.administrado.casilla)).toBe(true)
    expect(enlaceDisponible(RUTAS.administrado.ingresar)).toBe(true)
    expect(enlaceDisponible(RUTAS.administrado.invitacion)).toBe(true)
  })

  it('las pantallas del registro y de la casilla ya existen: no muestran el marcador ni «No encontramos esta página»', async () => {
    mostrar(RUTAS.administrado.registro)

    expect(await screen.findByRole('heading', { name: 'Abra su casilla electrónica' })).toBeInTheDocument()
    expect(screen.queryByText('No encontramos esta página')).toBeNull()
  })

  it.each(Object.entries(RUTAS_PENDIENTES))(
    '%s sigue sin pantalla (la implementa %s): si ya existe, quítela de RUTAS_PENDIENTES para mostrar sus enlaces',
    async (ruta) => {
      mostrar(ruta)

      // Sin pantalla, la ruta muestra el marcador o «No encontramos esta página»; con pantalla, otra cosa.
      const sinPantalla = await screen.findByText(/Esta pantalla estará disponible pronto\.|No encontramos esta página/).catch(() => null)
      expect(sinPantalla, `La ruta ${ruta} ya tiene una pantalla: quítela de RUTAS_PENDIENTES.`).not.toBeNull()
    },
  )
})
