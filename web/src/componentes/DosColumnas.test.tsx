import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { DosColumnas } from './DosColumnas'

/** T382 (RNF-30): en el celular las dos columnas se apilan; desde 1024 px van lado a lado dentro del ancho máximo. */
describe('DosColumnas', () => {
  it('muestra la columna izquierda antes que la derecha, para que en el celular se lean en ese orden', () => {
    render(<DosColumnas izquierda={<p>Datos</p>} derecha={<p>Acciones</p>} />)

    const izquierda = screen.getByText('Datos')
    const derecha = screen.getByText('Acciones')
    expect(izquierda.compareDocumentPosition(derecha) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
  })

  it('cada columna queda marcada para que las pantallas y las pruebas sepan cuál es', () => {
    render(<DosColumnas izquierda={<p>Datos</p>} derecha={<p>Acciones</p>} />)

    expect(screen.getByText('Datos').closest('[data-columna]')).toHaveAttribute('data-columna', 'izquierda')
    expect(screen.getByText('Acciones').closest('[data-columna]')).toHaveAttribute('data-columna', 'derecha')
  })

  it('desde 1024 px forma una cuadrícula de dos columnas con las dos alineadas arriba', () => {
    const { container } = render(<DosColumnas izquierda={<p>Datos</p>} derecha={<p>Acciones</p>} />)

    expect(container.firstElementChild).toHaveClass('lg:grid', 'lg:grid-cols-2', 'lg:items-start', 'lg:gap-8')
  })

  it('por debajo de 1024 px las columnas se apilan con la misma separación que el resto de la pantalla', () => {
    const { container } = render(<DosColumnas izquierda={<p>Datos</p>} derecha={<p>Acciones</p>} />)

    expect(container.firstElementChild).toHaveClass('flex', 'flex-col', 'gap-4')
  })

  it('las columnas pueden encogerse sin desbordar la cuadrícula (min-w-0)', () => {
    render(<DosColumnas izquierda={<p>Datos</p>} derecha={<p>Acciones</p>} />)

    expect(screen.getByText('Datos').closest('[data-columna]')).toHaveClass('min-w-0')
    expect(screen.getByText('Acciones').closest('[data-columna]')).toHaveClass('min-w-0')
  })
})
