import { render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { describe, expect, it } from 'vitest'
import { AnchoDePantalla, Boton, MigasDePan } from '.'

/*
 * T410 (RNF-31, lienzo versión 41): base de las pantallas de escritorio. Los botones miden lo que mide su texto, cada pantalla
 * tiene un solo ancho de contenido y la jerarquía se muestra con migas de pan.
 */

describe('Boton en escritorio (RNF-31, regla 1)', () => {
  it('el botón de ancho completo del celular mide su texto desde 1024 px', () => {
    render(<Boton anchoCompleto>Continuar</Boton>)
    expect(screen.getByRole('button', { name: 'Continuar' })).toHaveClass('w-full', 'lg:w-auto')
  })

  it('el botón sin ancho completo no ocupa todo el ancho', () => {
    render(<Boton>Continuar</Boton>)
    expect(screen.getByRole('button', { name: 'Continuar' })).not.toHaveClass('w-full')
  })

  it('en escritorio el texto del botón no se parte en dos líneas', () => {
    render(<Boton>Presentar este trámite</Boton>)
    expect(screen.getByRole('button')).toHaveClass('lg:whitespace-nowrap')
  })
})

describe('AnchoDePantalla (RNF-31, reglas 2, 3 y 4)', () => {
  const casos = [
    ['tarjeta', '28rem'],
    ['formulario', '35rem'],
    ['asistente', '45rem'],
    ['casilla', '50rem'],
    ['catalogo', '65rem'],
  ] as const

  it.each(casos)('el ancho «%s» es de %s y va centrado', (ancho, rem) => {
    render(
      <AnchoDePantalla ancho={ancho}>
        <p>Contenido</p>
      </AnchoDePantalla>,
    )
    const contenedor = screen.getByText('Contenido').parentElement
    expect(contenedor).toHaveAttribute('data-ancho', ancho)
    expect(contenedor).toHaveClass('mx-auto', 'w-full', `lg:max-w-[${rem}]`)
  })

  it('ningún ancho supera el tope de 72 rem de RNF-30', () => {
    for (const [, rem] of casos) {
      expect(Number.parseFloat(rem)).toBeLessThanOrEqual(72)
    }
  })
})

describe('MigasDePan (RNF-31, regla 7)', () => {
  it('lista la ruta, con enlaces y la página actual sin enlace', () => {
    render(
      <MemoryRouter>
        <MigasDePan
          elementos={[
            { etiqueta: 'Inicio', ruta: '/' },
            { etiqueta: 'Trámites', ruta: '/tramites' },
            { etiqueta: 'Certificado de estudios' },
          ]}
        />
      </MemoryRouter>,
    )
    const navegacion = screen.getByRole('navigation', { name: 'Ruta de navegación' })
    expect(navegacion.querySelectorAll('a')).toHaveLength(2)
    expect(screen.getByRole('link', { name: 'Trámites' })).toHaveAttribute('href', '/tramites')
    const actual = screen.getByText('Certificado de estudios')
    expect(actual).toHaveAttribute('aria-current', 'page')
    expect(actual.closest('a')).toBeNull()
  })

  it('los separadores son decorativos', () => {
    const { container } = render(
      <MemoryRouter>
        <MigasDePan elementos={[{ etiqueta: 'Inicio', ruta: '/' }, { etiqueta: 'Trámites' }]} />
      </MemoryRouter>,
    )
    expect(container.querySelector('[aria-hidden="true"]')).toHaveTextContent('/')
  })
})
