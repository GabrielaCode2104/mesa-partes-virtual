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
    // T176: Mi cuenta elige su diseño según el rol de la sesión, así que `GET /cuenta` responde una cuenta de administrado.
    fetch: vi.fn<typeof fetch>(async (entrada) =>
      new URL((entrada as Request).url).pathname.endsWith('/cuenta')
        ? Response.json({ roles: ['administrado'], tieneCasilla: true })
        : Response.json(INSTITUCION),
    ),
  })
  const consultas = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={consultas}>
      <RouterProvider router={crearEnrutadorEnMemoria('institucion', ruta, cliente)} />
    </QueryClientProvider>,
  )
}

describe('rutas pendientes', () => {
  it('no queda ninguna: T115 implementó las pantallas de recuperar la contraseña y de Mi cuenta', () => {
    // T098 implementó el registro y la casilla y T115 «¿Olvidó su contraseña?» y «Mi cuenta»: sus enlaces se muestran.
    expect(RUTAS_PENDIENTES).toEqual({})
  })

  it('un enlace solo se muestra si su pantalla existe', () => {
    expect(enlaceDisponible(RUTAS.administrado.olvideContrasena)).toBe(true)
    expect(enlaceDisponible(RUTAS.administrado.cuenta)).toBe(true)
    expect(enlaceDisponible(RUTAS.administrado.registro)).toBe(true)
    expect(enlaceDisponible(RUTAS.administrado.casilla)).toBe(true)
    expect(enlaceDisponible(RUTAS.administrado.ingresar)).toBe(true)
    expect(enlaceDisponible(RUTAS.administrado.invitacion)).toBe(true)
  })

  it.each([
    [RUTAS.administrado.registro, 'Abra su casilla electrónica'],
    [RUTAS.administrado.olvideContrasena, 'Recupere su contraseña'],
    [RUTAS.administrado.restablecerContrasena, 'El enlace ya no sirve'],
    [RUTAS.administrado.cuenta, 'Mi cuenta'],
  ])('la pantalla de %s ya existe: no muestra el marcador ni «No encontramos esta página»', async (ruta, titulo) => {
    mostrar(ruta)

    expect(await screen.findByRole('heading', { name: titulo })).toBeInTheDocument()
    expect(screen.queryByText('No encontramos esta página')).toBeNull()
    expect(screen.queryByText(/Esta pantalla estará disponible pronto\./)).toBeNull()
  })

  // Si vuelve a haber rutas pendientes, cada una debe seguir sin pantalla; sin ninguna, la lista vacía ya lo comprueba.
  it.each(Object.entries(RUTAS_PENDIENTES).length === 0 ? [['(ninguna)', '']] : Object.entries(RUTAS_PENDIENTES))(
    '%s sigue sin pantalla (la implementa %s): si ya existe, quítela de RUTAS_PENDIENTES para mostrar sus enlaces',
    async (ruta) => {
      if (ruta === '(ninguna)') {
        expect(Object.keys(RUTAS_PENDIENTES)).toHaveLength(0)
        return
      }
      mostrar(ruta)

      // Sin pantalla, la ruta muestra el marcador o «No encontramos esta página»; con pantalla, otra cosa.
      const sinPantalla = await screen.findByText(/Esta pantalla estará disponible pronto\.|No encontramos esta página/).catch(() => null)
      expect(sinPantalla, `La ruta ${ruta} ya tiene una pantalla: quítela de RUTAS_PENDIENTES.`).not.toBeNull()
    },
  )
})
