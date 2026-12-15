import { render, screen, within } from '@testing-library/react'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { describe, expect, it } from 'vitest'
import { renderizar } from '../../pruebas/ayudas'
import { DisenoDeAdministracion, SECCIONES_DE_ADMINISTRACION } from './DisenoDeAdministracion'

/** Navegación del panel de administración (T126; pantallas 7 y 23 a 29, RNF-14, RNF-17). */
describe('DisenoDeAdministracion', () => {
  it('ofrece las secciones del lienzo, Trámites (T233) y Mi cuenta (T176), con enlaces a sus rutas', () => {
    expect(SECCIONES_DE_ADMINISTRACION.map((s) => s.etiqueta)).toEqual([
      'Personal',
      'Áreas',
      'Horario de atención',
      'Días inhábiles',
      'Trámites',
      'Pagos en línea',
      'Auditoría',
      'Mi cuenta',
    ])

    renderizar(<DisenoDeAdministracion />, { ruta: '/institucion/areas' })

    const navegacion = screen.getByRole('navigation', { name: 'Secciones de administración' })
    expect(within(navegacion).getAllByRole('link').map((e) => e.getAttribute('href'))).toEqual([
      '/institucion',
      '/institucion/areas',
      '/institucion/horario',
      '/institucion/dias-inhabiles',
      '/institucion/tramites',
      '/institucion/pagos',
      '/institucion/auditoria',
      '/cuenta',
    ])
  })

  it('T521: toda pantalla secundaria ofrece «Volver al panel» como enlace, y el panel mismo no', () => {
    const { unmount } = renderizar(<DisenoDeAdministracion />, { ruta: '/institucion/areas' })
    expect(screen.getByRole('link', { name: 'Volver al panel' })).toHaveAttribute('href', '/institucion')
    expect(screen.queryByRole('button', { name: 'Volver al panel' })).toBeNull()
    unmount()

    const otra = renderizar(<DisenoDeAdministracion />, { ruta: '/institucion/personal/invitar' })
    expect(screen.getByRole('link', { name: 'Volver al panel' })).toHaveAttribute('href', '/institucion')
    otra.unmount()

    renderizar(<DisenoDeAdministracion />, { ruta: '/institucion' })
    expect(screen.queryByRole('link', { name: 'Volver al panel' })).toBeNull()
  })

  it('Trámites sigue marcada en el formulario de un trámite nuevo y en el de edición (T233)', () => {
    const { unmount } = renderizar(<DisenoDeAdministracion />, { ruta: '/institucion/tramites/nuevo' })
    expect(screen.getByRole('link', { name: 'Trámites' })).toHaveAttribute('aria-current', 'page')
    unmount()

    renderizar(<DisenoDeAdministracion />, { ruta: '/institucion/tramites/0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b61' })
    expect(screen.getByRole('link', { name: 'Trámites' })).toHaveAttribute('aria-current', 'page')
  })

  it('Mi cuenta queda marcada cuando se está en la cuenta (T176)', () => {
    renderizar(<DisenoDeAdministracion />, { ruta: '/cuenta' })

    expect(screen.getByRole('link', { name: 'Mi cuenta' })).toHaveAttribute('aria-current', 'page')
    expect(screen.getByRole('link', { name: 'Personal' })).not.toHaveAttribute('aria-current')
  })

  it('marca la sección actual con aria-current', () => {
    renderizar(<DisenoDeAdministracion />, { ruta: '/institucion/horario' })

    expect(screen.getByRole('link', { name: 'Horario de atención' })).toHaveAttribute('aria-current', 'page')
    expect(screen.getByRole('link', { name: 'Personal' })).not.toHaveAttribute('aria-current')
  })

  it('Personal sigue marcada en las pantallas que cuelgan de ella (invitar y buscar administrados)', () => {
    const { unmount } = renderizar(<DisenoDeAdministracion />, { ruta: '/institucion/personal/invitar' })
    expect(screen.getByRole('link', { name: 'Personal' })).toHaveAttribute('aria-current', 'page')
    unmount()

    renderizar(<DisenoDeAdministracion />, { ruta: '/institucion/administrados' })
    expect(screen.getByRole('link', { name: 'Personal' })).toHaveAttribute('aria-current', 'page')
  })

  it('muestra la pantalla de la sección al lado de la navegación', () => {
    const enrutador = createMemoryRouter(
      [{ element: <DisenoDeAdministracion />, children: [{ path: '/institucion', element: <p>Contenido de la sección</p> }] }],
      { initialEntries: ['/institucion'] },
    )
    render(<RouterProvider router={enrutador} />)

    expect(screen.getByText('Contenido de la sección')).toBeInTheDocument()
  })
})
