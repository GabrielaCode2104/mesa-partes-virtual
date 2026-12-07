import { screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { renderizar } from '../../../pruebas/ayudas'
import { AsistenteDePresentacion, CabeceraDelPaso, PasosDeLaPresentacion } from './comunes'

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
  it('es una columna de 45 rem con migas hasta «Presentar»', () => {
    renderizar(
      <AsistenteDePresentacion paso={2} tramiteId="t1" tramite={{ nombre: 'Certificado de estudios' }}>
        <p>Contenido</p>
      </AsistenteDePresentacion>,
    )

    expect(document.querySelector('[data-ancho="asistente"]')).toHaveClass('lg:max-w-[45rem]')
    const migas = screen.getByRole('navigation', { name: 'Ruta de navegación' })
    expect(within(migas).getByRole('link', { name: 'Trámites' })).toHaveAttribute('href', '/tramites')
    expect(within(migas).getByRole('link', { name: 'Certificado de estudios' })).toHaveAttribute('href', '/tramites/t1')
    expect(within(migas).getByText('Presentar')).toHaveAttribute('aria-current', 'page')
    expect(screen.getByText('Contenido')).toBeInTheDocument()
  })

  it('sin conocer el trámite todavía usa «Trámite» en las migas', () => {
    renderizar(
      <AsistenteDePresentacion paso={2} tramiteId="t1" tramite={undefined}>
        <p>Contenido</p>
      </AsistenteDePresentacion>,
    )

    const migas = screen.getByRole('navigation', { name: 'Ruta de navegación' })
    expect(within(migas).getByRole('link', { name: 'Trámite' })).toHaveAttribute('href', '/tramites/t1')
  })
})

describe('CabeceraDelPaso (T424)', () => {
  it('la línea «Trámite X · costo» va debajo del título y de la descripción', () => {
    renderizar(<CabeceraDelPaso paso={2} titulo="¿Para quién es el trámite?" descripcion="Indique a nombre de quién." tramite={{ nombre: 'Certificado de estudios', costo: '30.00' }} />)

    const titulo = screen.getByRole('heading', { level: 1 })
    const descripcion = screen.getByText('Indique a nombre de quién.')
    const linea = screen.getByText(/S\/ 30\.00/)
    expect(within(linea).getByText('Certificado de estudios', { selector: 'strong' })).toBeInTheDocument()
    expect(titulo.compareDocumentPosition(descripcion) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    expect(descripcion.compareDocumentPosition(linea) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
  })

  it('sin conocer el trámite no inventa la línea', () => {
    renderizar(<CabeceraDelPaso paso={2} titulo="¿Para quién es el trámite?" tramite={undefined} />)

    expect(document.querySelector('strong')).toBeNull()
  })

  it('un trámite gratuito dice Gratuito', () => {
    renderizar(<CabeceraDelPaso paso={3} titulo="Adjunte" tramite={{ nombre: 'Constancia', costo: '0.00' }} />)

    expect(screen.getByText(/Gratuito/)).toBeInTheDocument()
  })
})
