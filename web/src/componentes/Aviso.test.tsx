import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { Aviso } from './Aviso'

describe('Aviso', () => {
  it('un error se anuncia a los lectores de pantalla con role="alert"', () => {
    render(<Aviso tono="error">No se pudo guardar.</Aviso>)
    expect(screen.getByRole('alert')).toHaveTextContent('No se pudo guardar.')
  })

  it('un éxito se anuncia con role="status"', () => {
    render(<Aviso tono="exito">Guardado.</Aviso>)
    expect(screen.getByRole('status')).toHaveTextContent('Guardado.')
  })

  it('una nota es informativa y no interrumpe: role="note"', () => {
    render(<Aviso tono="nota">Queda en la auditoría.</Aviso>)
    expect(screen.getByRole('note')).toHaveTextContent('Queda en la auditoría.')
  })

  it('el icono es decorativo: el significado lo da el texto', () => {
    const { container } = render(<Aviso tono="error">Error.</Aviso>)
    expect(container.querySelector('svg')).toHaveAttribute('aria-hidden', 'true')
  })

  it('por defecto es una nota', () => {
    render(<Aviso>Texto</Aviso>)
    expect(screen.getByRole('note')).toBeInTheDocument()
  })
})
