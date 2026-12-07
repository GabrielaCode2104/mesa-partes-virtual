import { screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { renderizar } from '../../../pruebas/ayudas'
import { AsistenteDePresentacion, PasosDeLaPresentacion } from './comunes'

/*
 * T415 (RNF-31, reglas 3, 4 y 7; lienzo versión 41): el asistente de presentar va en una columna centrada de 45 rem, con migas
 * de pan, un indicador numerado de pasos y «Volver» con la acción principal al pie.
 */

describe('PasosDeLaPresentacion', () => {
  it('lista los cuatro pasos numerados, con los hechos, el actual y los pendientes', () => {
    renderizar(<PasosDeLaPresentacion actual={3} />)

    const pasos = within(screen.getByRole('list', { name: 'Pasos para presentar el trámite' })).getAllByRole('listitem')
    expect(pasos.map((paso) => paso.textContent)).toEqual(['Trámite', 'Para quién', '3Documentos', '4Enviar'])
    expect(pasos.map((paso) => paso.getAttribute('data-estado'))).toEqual(['hecho', 'hecho', 'actual', 'pendiente'])
    expect(pasos[2]).toHaveAttribute('aria-current', 'step')
    expect(pasos[0]).not.toHaveAttribute('aria-current')
  })

  it('en el paso 2 el primero está hecho y el segundo es el actual', () => {
    renderizar(<PasosDeLaPresentacion actual={2} />)

    const pasos = within(screen.getByRole('list', { name: 'Pasos para presentar el trámite' })).getAllByRole('listitem')
    expect(pasos.map((paso) => paso.getAttribute('data-estado'))).toEqual(['hecho', 'actual', 'pendiente', 'pendiente'])
  })
})

describe('AsistenteDePresentacion', () => {
  it('es una columna de 45 rem con migas hasta «Presentar» y el resumen del trámite', () => {
    renderizar(
      <AsistenteDePresentacion paso={2} tramiteId="t1" tramite={{ nombre: 'Certificado de estudios', costo: '30.00' }}>
        <p>Contenido</p>
      </AsistenteDePresentacion>,
    )

    expect(document.querySelector('[data-ancho="asistente"]')).toHaveClass('lg:max-w-[45rem]')
    const migas = screen.getByRole('navigation', { name: 'Ruta de navegación' })
    expect(within(migas).getByRole('link', { name: 'Trámites' })).toHaveAttribute('href', '/tramites')
    expect(within(migas).getByRole('link', { name: 'Certificado de estudios' })).toHaveAttribute('href', '/tramites/t1')
    expect(within(migas).getByText('Presentar')).toHaveAttribute('aria-current', 'page')
    expect(screen.getByText('Certificado de estudios', { selector: 'strong' })).toBeInTheDocument()
    expect(screen.getByText(/S\/ 30\.00/)).toBeInTheDocument()
    expect(screen.getByText('Contenido')).toBeInTheDocument()
  })

  it('sin conocer el trámite todavía usa «Trámite» en las migas y no inventa el resumen', () => {
    renderizar(
      <AsistenteDePresentacion paso={2} tramiteId="t1" tramite={undefined}>
        <p>Contenido</p>
      </AsistenteDePresentacion>,
    )

    const migas = screen.getByRole('navigation', { name: 'Ruta de navegación' })
    expect(within(migas).getByRole('link', { name: 'Trámite' })).toHaveAttribute('href', '/tramites/t1')
    expect(document.querySelector('strong')).toBeNull()
  })
})
