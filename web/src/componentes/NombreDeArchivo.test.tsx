import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { NombreDeArchivo } from './NombreDeArchivo'

/* T375 (RNF-29 d): el nombre acortado se ve, y el nombre completo sigue disponible para lectores de pantalla y al pasar el puntero. */

describe('NombreDeArchivo', () => {
  const LARGO = 'partida-de-nacimiento-del-estudiante.pdf'

  it('muestra el nombre acortado y deja el completo en el título y para lectores de pantalla', () => {
    const { container } = render(<NombreDeArchivo nombre={LARGO} />)

    expect(container.querySelector('[aria-hidden="true"]')).toHaveTextContent('partida-de-naci….pdf')
    expect(screen.getByTitle(LARGO)).toBeInTheDocument()
    expect(container.querySelector('.sr-only')).toHaveTextContent(LARGO)
  })

  it('un nombre corto se ve completo y no repite el texto para lectores de pantalla', () => {
    const { container } = render(<NombreDeArchivo nombre="solicitud.pdf" />)

    expect(screen.getByText('solicitud.pdf')).toBeInTheDocument()
    expect(container.querySelector('.sr-only')).toBeNull()
    expect(container.querySelector('[title]')).toBeNull()
  })
})
