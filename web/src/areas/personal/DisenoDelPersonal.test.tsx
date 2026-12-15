import { screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { renderizar } from '../../pruebas/ayudas'
import { DisenoDelPersonal } from './DisenoDelPersonal'

/** Navegación del personal de gestión (T291; pantallas 52 a 57) y su salida a la bandeja (T521, FR-335). */
describe('DisenoDelPersonal', () => {
  it('ofrece Bandeja y Mi cuenta', () => {
    renderizar(<DisenoDelPersonal />, { ruta: '/institucion/bandeja' })

    expect(screen.getByRole('link', { name: 'Bandeja' })).toHaveAttribute('href', '/institucion/bandeja')
    expect(screen.getByRole('link', { name: 'Mi cuenta' })).toHaveAttribute('href', '/cuenta')
  })

  it('T521: una pantalla secundaria ofrece «Volver a la bandeja» como enlace', () => {
    renderizar(<DisenoDelPersonal />, { ruta: '/institucion/expedientes/abc/notificar' })

    expect(screen.getByRole('link', { name: 'Volver a la bandeja' })).toHaveAttribute('href', '/institucion/bandeja')
    expect(screen.queryByRole('button', { name: 'Volver a la bandeja' })).toBeNull()
  })

  it('T521: Mi cuenta también ofrece el regreso a la bandeja', () => {
    renderizar(<DisenoDelPersonal />, { ruta: '/cuenta' })

    expect(screen.getByRole('link', { name: 'Volver a la bandeja' })).toHaveAttribute('href', '/institucion/bandeja')
  })

  it('T521: en la bandeja misma no hay «Volver a la bandeja»', () => {
    renderizar(<DisenoDelPersonal />, { ruta: '/institucion/bandeja' })

    expect(screen.queryByRole('link', { name: 'Volver a la bandeja' })).toBeNull()
  })
})
