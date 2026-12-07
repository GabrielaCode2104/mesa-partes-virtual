import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import { RouterProvider } from 'react-router'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { crearClienteDeApi } from '../api/cliente'
import { aplicarAcentoInstitucional, VARIABLE_DEL_ACENTO } from '../areas/comun/ContextoDeInstitucion'
import { problema, simularApi } from '../pruebas/ayudas'
import { accesoDelAnfitrion } from './areas'
import { crearEnrutadorEnMemoria } from './rutas'

const INSTITUCION = {
  nombre: 'Colegio Los Andes',
  tipo: 'privada',
  subdominio: 'losandes',
  colorInstitucional: '#1F4E79',
}

function clienteQueResponde(respuesta: () => Response) {
  return crearClienteDeApi({ baseUrl: 'http://institucion.prueba/api', fetch: vi.fn<typeof fetch>(async () => respuesta()) })
}

/** Cuenta que devuelve `GET /cuenta` para una persona del personal con el rol indicado (T169). */
function cuentaDe(rol: string, nombres = 'Rosa Mendoza Quispe', areaNombre: string | null = null, tieneCasilla = false) {
  return {
    tieneCasilla,
    dniEnmascarado: '****8912',
    nombres,
    correoEnmascarado: 'r********@ejemplo.pe',
    celularEnmascarado: '*******321',
    segundoFactorActivo: true,
    segundoFactorObligatorio: true,
    roles: [rol],
    areaNombre,
  }
}

/** Cliente cuyas respuestas son las que necesitan las pantallas del panel de administración. */
function clienteDelPanel(cuenta: () => Response = () => Response.json(cuentaDe('administrador_institucion'))) {
  const respuestas: Record<string, () => Response> = {
    '/institucion/actual': () => Response.json(INSTITUCION),
    '/cuenta': cuenta,
    '/admin/personal': () => Response.json([]),
    '/admin/areas': () => Response.json([]),
    '/admin/horario': () => Response.json({ tramos: [] }),
    '/tramites': () => Response.json({ tramites: [] }),
    '/admin/tramites': () => Response.json({ tramites: [] }),
    '/admin/dias-inhabiles': () => Response.json([]),
    '/admin/auditoria': () => Response.json({ pagina: 1, totalPaginas: 0, eventos: [] }),
    // T291: la bandeja del personal y sus alertas.
    '/gestion/bandeja': () => Response.json({ elementos: [], total: 0, pagina: 1, resumen: { enRevision: 0, porVencer: 0, vencidos: 0, observados: 0 } }),
    '/gestion/alertas': () => Response.json({ porVencer: 0, vencidos: 0 }),
  }
  return crearClienteDeApi({
    baseUrl: 'http://institucion.prueba/api',
    fetch: vi.fn<typeof fetch>(async (entrada) => {
      const ruta = new URL((entrada as Request).url).pathname.replace(/^\/api/, '')
      return respuestas[ruta]?.() ?? Response.json({})
    }),
  })
}

function mostrar(acceso: 'institucion' | 'plataforma', ruta: string, cliente = clienteQueResponde(() => Response.json(INSTITUCION))) {
  const consultas = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={consultas}>
      <RouterProvider router={crearEnrutadorEnMemoria(acceso, ruta, cliente)} />
    </QueryClientProvider>,
  )
}

afterEach(() => {
  document.documentElement.style.removeProperty(VARIABLE_DEL_ACENTO)
})

describe('accesoDelAnfitrion', () => {
  it.each([
    ['admin.mesadepartesvirtual.win', 'plataforma'],
    ['ADMIN.mesadepartesvirtual.win', 'plataforma'],
    ['losandes.mesadepartesvirtual.win', 'institucion'],
    ['administrador.mesadepartesvirtual.win', 'institucion'],
    ['localhost', 'institucion'],
  ])('%s es de %s', (anfitrion, esperado) => {
    expect(accesoDelAnfitrion(anfitrion)).toBe(esperado)
  })
})

describe('aplicarAcentoInstitucional', () => {
  it('fija el color como variable CSS', () => {
    aplicarAcentoInstitucional('#1F4E79')
    expect(document.documentElement.style.getPropertyValue(VARIABLE_DEL_ACENTO)).toBe('#1F4E79')
  })

  it.each(['red', '#12345', 'url(javascript:alert(1))', '#1F4E79; background: red'])(
    'ignora el valor no válido %j',
    (color) => {
      aplicarAcentoInstitucional(color)
      expect(document.documentElement.style.getPropertyValue(VARIABLE_DEL_ACENTO)).toBe('')
    },
  )
})

/** Cliente de una persona administrada con sesión (T176): su cuenta trae el rol y si tiene casilla activa. */
function clienteDelAdministrado(tieneCasilla = true) {
  return clienteDelPanel(() => Response.json(cuentaDe('administrado', 'Ana Torres Rojas', null, tieneCasilla)))
}

describe('rutas de una institución', () => {
  it('cargan la institución, muestran su encabezado y aplican su acento', async () => {
    mostrar('institucion', '/cuenta', clienteDelAdministrado())

    expect(await screen.findByText('Colegio Los Andes')).toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'Mi cuenta' })).toBeInTheDocument()
    expect(document.documentElement.style.getPropertyValue(VARIABLE_DEL_ACENTO)).toBe('#1F4E79')
  })

  it('Mi cuenta ofrece cerrar sesión, una sola vez, desde el encabezado del diseño con sesión (T146, T098)', async () => {
    mostrar('institucion', '/cuenta', clienteDelAdministrado())

    expect(await screen.findByRole('button', { name: 'Cerrar sesión' })).toBeInTheDocument()
    expect(screen.getAllByRole('button', { name: 'Cerrar sesión' })).toHaveLength(1)
  })

  it('el administrado con sesión ve la navegación inferior con Casilla, Trámites y Mi cuenta (T098, T115; T365, FR-279)', async () => {
    mostrar('institucion', '/cuenta', clienteDelAdministrado())

    expect(await screen.findByRole('heading', { name: 'Mi cuenta' })).toBeInTheDocument()
    const navegacion = await screen.findByRole('navigation', { name: 'Navegación principal' })
    expect(within(navegacion).getAllByRole('link').map((enlace) => enlace.textContent)).toEqual(['Casilla', 'Trámites', 'Mi cuenta'])
    expect(within(navegacion).getByRole('link', { name: 'Mi cuenta' })).toHaveAttribute('aria-current', 'page')
  })

  describe('Mi cuenta usa el diseño del inicio de cada rol (T176, escenario 20)', () => {
    it('el administrado la ve en la columna de celular, sin el menú del personal ni el del panel', async () => {
      mostrar('institucion', '/cuenta', clienteDelAdministrado())

      expect(await screen.findByRole('heading', { name: 'Mi cuenta' })).toBeInTheDocument()
      expect(screen.queryByRole('navigation', { name: 'Secciones de administración' })).toBeNull()
      expect(screen.queryByRole('navigation', { name: 'Secciones del personal' })).toBeNull()
    })

    it('la pestaña Casilla solo aparece si la cuenta tiene una casilla activa', async () => {
      mostrar('institucion', '/cuenta', clienteDelAdministrado(false))

      expect(await screen.findByRole('heading', { name: 'Mi cuenta' })).toBeInTheDocument()
      expect(screen.queryByRole('link', { name: 'Casilla' })).toBeNull()
      expect(screen.queryByRole('navigation', { name: 'Navegación principal' })).toBeNull()
    })

    it('el administrador de la institución la ve dentro del panel, con Mi cuenta marcada en el menú lateral', async () => {
      mostrar('institucion', '/cuenta', clienteDelPanel())

      expect(await screen.findByRole('heading', { name: 'Mi cuenta' })).toBeInTheDocument()
      const menu = screen.getByRole('navigation', { name: 'Secciones de administración' })
      expect(within(menu).getByRole('link', { name: 'Mi cuenta' })).toHaveAttribute('aria-current', 'page')
      expect(screen.queryByRole('navigation', { name: 'Navegación principal' })).toBeNull()
      expect(screen.queryByRole('navigation', { name: 'Secciones del personal' })).toBeNull()
    })

    it('el menú del panel ofrece Mi cuenta desde cualquier sección', async () => {
      mostrar('institucion', '/institucion/auditoria', clienteDelPanel())

      const menu = await screen.findByRole('navigation', { name: 'Secciones de administración' })
      expect(within(menu).getByRole('link', { name: 'Mi cuenta' })).toHaveAttribute('href', '/cuenta')
    })

    it.each([
      ['mesa_partes', 'Lucía Ayala Pariona'],
      ['responsable_area', 'Carlos Huamaní Rojas'],
      ['director', 'Jorge Palomino Ccori'],
    ])('el rol %s la ve en el escritorio con el menú del personal y Mi cuenta marcada, sin el menú del administrador (T291)', async (rol, nombres) => {
      mostrar('institucion', '/cuenta', clienteDelPanel(() => Response.json(cuentaDe(rol, nombres, 'Dirección'))))

      expect(await screen.findByRole('heading', { name: 'Mi cuenta' })).toBeInTheDocument()
      const menu = screen.getByRole('navigation', { name: 'Secciones del personal' })
      expect(within(menu).getByRole('link', { name: 'Bandeja' })).toHaveAttribute('href', '/institucion/bandeja')
      expect(within(menu).getByRole('link', { name: 'Mi cuenta' })).toHaveAttribute('aria-current', 'page')
      expect(screen.queryByRole('navigation', { name: 'Secciones de administración' })).toBeNull()
      expect(screen.queryByRole('navigation', { name: 'Navegación principal' })).toBeNull()
      expect(screen.getAllByRole('button', { name: 'Cerrar sesión' })).toHaveLength(1)
    })

    it('sin sesión, Mi cuenta lleva a iniciar sesión', async () => {
      mostrar('institucion', '/cuenta', clienteDelPanel(() => problema(401, 'no_autenticado')))

      expect(await screen.findByRole('heading', { name: 'Ingresar a Mesa de Partes Virtual' })).toBeInTheDocument()
    })
  })

  it.each(['/', '/ingresar', '/ingresar/verificacion', '/seguridad/segundo-factor', '/invitacion'])(
    'la pantalla de acceso %s no muestra la navegación inferior (prototipos 5, 6, 9 y 15 a 18)',
    async (ruta) => {
      mostrar('institucion', ruta)

      // En la portada el nombre aparece en el encabezado y en el título: basta con que la institución haya cargado.
      expect((await screen.findAllByText('Colegio Los Andes')).length).toBeGreaterThan(0)
      expect(screen.queryByRole('navigation', { name: 'Navegación principal' })).not.toBeInTheDocument()
    },
  )

  it('el personal usa el diseño de escritorio, sin navegación inferior, con la navegación del panel (T126)', async () => {
    mostrar('institucion', '/institucion', clienteDelPanel())

    expect(await screen.findByRole('heading', { name: 'Personal de la institución' })).toBeInTheDocument()
    expect(screen.getByRole('navigation', { name: 'Secciones de administración' })).toBeInTheDocument()
    expect(screen.queryByRole('navigation', { name: 'Navegación principal' })).toBeNull()
  })

  it.each([
    ['/institucion/areas', 'Áreas de la institución'],
    ['/institucion/personal/invitar', 'Invitar personal'],
    ['/institucion/horario', 'Horario de atención'],
    ['/institucion/dias-inhabiles', 'Días inhábiles'],
    ['/institucion/auditoria', 'Auditoría'],
    ['/institucion/administrados', 'Restablecer el segundo factor de un administrado'],
  ])('la ruta %s muestra su pantalla dentro del panel de administración (T126)', async (ruta, titulo) => {
    mostrar('institucion', ruta, clienteDelPanel())

    expect(await screen.findByRole('heading', { level: 1, name: titulo })).toBeInTheDocument()
    expect(screen.getByRole('navigation', { name: 'Secciones de administración' })).toBeInTheDocument()
  })

  describe('cada persona del personal ve solo lo que puede usar (T169, escenarios 6 y 16)', () => {
    const SIN_PANEL = [
      ['mesa_partes', 'Lucía Ayala Pariona', 'Secretaría', 'Bandeja de mesa de partes'],
      ['responsable_area', 'Carlos Huamaní Rojas', 'Coordinación académica', 'Bandeja de su área'],
      ['director', 'Jorge Palomino Ccori', 'Dirección', 'Bandeja de dirección'], // con área, enmienda 19 (T402)
    ] as const

    it.each(SIN_PANEL)(
      'el rol %s abre /institucion y llega a su bandeja, con el menú del personal y sin el del administrador (T291)',
      async (rol, nombres, area, tituloDeLaBandeja) => {
        mostrar('institucion', '/institucion', clienteDelPanel(() => Response.json(cuentaDe(rol, nombres, area))))

        expect(await screen.findByRole('heading', { level: 1, name: tituloDeLaBandeja })).toBeInTheDocument()
        const menu = screen.getByRole('navigation', { name: 'Secciones del personal' })
        expect(within(menu).getAllByRole('link').map((enlace) => enlace.textContent)).toEqual(['Bandeja', 'Mi cuenta'])
        expect(within(menu).getByRole('link', { name: 'Bandeja' })).toHaveAttribute('aria-current', 'page')
        expect(within(menu).getByRole('link', { name: 'Mi cuenta' })).toHaveAttribute('href', '/cuenta')
        expect(screen.getAllByRole('button', { name: 'Cerrar sesión' })).toHaveLength(1)
        expect(screen.queryByRole('navigation', { name: 'Secciones de administración' })).toBeNull()
        expect(screen.queryByRole('link', { name: 'Personal' })).toBeNull()
        expect(screen.queryByRole('link', { name: 'Auditoría' })).toBeNull()
      },
    )

    it('la bandeja se abre directo en /institucion/bandeja', async () => {
      mostrar('institucion', '/institucion/bandeja', clienteDelPanel(() => Response.json(cuentaDe('mesa_partes', 'Lucía Ayala Pariona', 'Secretaría'))))

      expect(await screen.findByRole('heading', { level: 1, name: 'Bandeja de mesa de partes' })).toBeInTheDocument()
    })

    it('la ruta de la bienvenida ya no existe', async () => {
      mostrar('institucion', '/institucion/bienvenida', clienteDelPanel(() => Response.json(cuentaDe('mesa_partes', 'Lucía Ayala Pariona', 'Secretaría'))))

      expect(await screen.findByText('No encontramos esta página')).toBeInTheDocument()
    })

    it.each(['/institucion/areas', '/institucion/horario', '/institucion/dias-inhabiles', '/institucion/auditoria', '/institucion/personal/invitar', '/institucion/administrados'])(
      'quien no es administrador y abre a mano %s vuelve a su bandeja',
      async (ruta) => {
        mostrar('institucion', ruta, clienteDelPanel(() => Response.json(cuentaDe('director', 'Jorge Palomino Ccori', 'Dirección'))))

        expect(await screen.findByRole('heading', { level: 1, name: 'Bandeja de dirección' })).toBeInTheDocument()
        expect(screen.queryByRole('navigation', { name: 'Secciones de administración' })).toBeNull()
      },
    )

    it('el administrador de la institución sigue viendo el panel completo con sus secciones, Trámites y Mi cuenta', async () => {
      mostrar('institucion', '/institucion', clienteDelPanel())

      expect(await screen.findByRole('heading', { name: 'Personal de la institución' })).toBeInTheDocument()
      const menu = screen.getByRole('navigation', { name: 'Secciones de administración' })
      expect(within(menu).getAllByRole('link').map((enlace) => enlace.textContent)).toEqual([
        'Personal',
        'Áreas',
        'Horario de atención',
        'Días inhábiles',
        'Trámites',
        'Pagos en línea',
        'Auditoría',
        'Mi cuenta',
      ])
    })

    it('el administrador de una institución privada ve la lista de trámites con el rótulo Tarifario (T233, T235)', async () => {
      mostrar('institucion', '/institucion/tramites', clienteDelPanel())

      expect(await screen.findByRole('heading', { name: 'Trámites (Tarifario)' })).toBeInTheDocument()
      expect(screen.getByRole('link', { name: 'Trámites' })).toHaveAttribute('aria-current', 'page')
    })

    it('el administrador abre el formulario de un trámite nuevo (T233)', async () => {
      mostrar('institucion', '/institucion/tramites/nuevo', clienteDelPanel())

      expect(await screen.findByRole('heading', { name: 'Nuevo trámite del Tarifario' })).toBeInTheDocument()
    })

    it('el administrador de la institución sin sesión, las rutas de trámites llevan a iniciar sesión (T233)', async () => {
      const cliente = clienteDelPanel(() => problema(401, 'no_autenticado'))
      mostrar('institucion', '/institucion/tramites', cliente)

      expect(await screen.findByRole('heading', { name: /Ingrese|Ingresar/ })).toBeInTheDocument()
    })

    it('el administrador que abre la bandeja vuelve al panel', async () => {
      mostrar('institucion', '/institucion/bandeja', clienteDelPanel())

      expect(await screen.findByRole('heading', { name: 'Personal de la institución' })).toBeInTheDocument()
    })

    it('sin sesión, las rutas del panel y la bandeja llevan a iniciar sesión', async () => {
      const sinSesion = () =>
        new Response(JSON.stringify({ type: 'about:blank', title: 'No autenticado', status: 401, codigo: 'no_autenticado' }), {
          status: 401,
          headers: { 'Content-Type': 'application/problem+json' },
        })
      mostrar('institucion', '/institucion/horario', clienteDelPanel(sinSesion))

      expect(await screen.findByRole('heading', { name: 'Ingresar a Mesa de Partes Virtual' })).toBeInTheDocument()
    })
  })

  it('sin sesión, abrir la bandeja lleva a iniciar sesión (T291)', async () => {
    mostrar('institucion', '/institucion/bandeja', clienteDelPanel(() => problema(401, 'no_autenticado')))

    expect(await screen.findByRole('heading', { name: 'Ingresar a Mesa de Partes Virtual' })).toBeInTheDocument()
  })

  it('el catálogo público de trámites se ve sin sesión, con el rótulo de la institución (T232, T235)', async () => {
    mostrar('institucion', '/tramites', clienteDelPanel(() => problema(401, 'no_autenticado')))

    expect(await screen.findByRole('heading', { level: 1, name: 'Trámites · Tarifario' })).toBeInTheDocument()
  })

  it('un subdominio desconocido muestra la pantalla 12 con el mensaje en español (T085)', async () => {
    const cliente = clienteQueResponde(
      () =>
        new Response(
          JSON.stringify({ type: 'about:blank', title: 'No encontrada', status: 404, codigo: 'institucion_no_encontrada' }),
          { status: 404, headers: { 'Content-Type': 'application/problem+json' } },
        ),
    )
    mostrar('institucion', '/', cliente)

    expect(await screen.findByRole('heading', { name: 'No encontramos esta institución' })).toBeInTheDocument()
    expect(screen.getByText(/Revise que la dirección esté bien escrita/)).toBeInTheDocument()
  })

  it('una institución desactivada muestra que no está disponible', async () => {
    const cliente = clienteQueResponde(
      () =>
        new Response(
          JSON.stringify({ type: 'about:blank', title: 'Prohibido', status: 403, codigo: 'institucion_no_disponible' }),
          { status: 403, headers: { 'Content-Type': 'application/problem+json' } },
        ),
    )
    mostrar('institucion', '/', cliente)

    expect(await screen.findByText(/no está disponible por ahora/)).toBeInTheDocument()
  })

  it('una ruta desconocida muestra la página no encontrada', async () => {
    mostrar('institucion', '/no-existe')

    expect(await screen.findByText('No encontramos esta página')).toBeInTheDocument()
  })

  it('no existen rutas de la plataforma en una institución', async () => {
    mostrar('institucion', '/plataforma')

    expect(await screen.findByText('No encontramos esta página')).toBeInTheDocument()
  })
})

describe('rutas de la plataforma', () => {
  it('la raíz lleva a la lista de instituciones sin cargar ninguna institución actual (T086)', async () => {
    const api = simularApi({
      'GET /plataforma/instituciones': () => Response.json({ superadministradoresActivos: 2, instituciones: [] }),
    })
    mostrar('plataforma', '/', api.cliente)

    expect(await screen.findByRole('heading', { name: 'Instituciones' })).toBeInTheDocument()
    expect(api.veces('GET /institucion/actual')).toBe(0)
  })

  it('no existen las rutas del administrado ni del personal', async () => {
    mostrar('plataforma', '/casilla')

    expect(await screen.findByText('No encontramos esta página')).toBeInTheDocument()
  })
})
