import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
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

/** RNF-16 (T153): al aparecer un error la pantalla se desplaza hasta él y le mueve el foco. */
describe('Aviso de error: desplazamiento y foco (RNF-16)', () => {
  const desplazar = vi.fn()

  beforeEach(() => {
    desplazar.mockClear()
    Element.prototype.scrollIntoView = desplazar
  })

  it('al aparecer, el error recibe el foco y la pantalla se desplaza hasta él', () => {
    render(<Aviso tono="error">No se pudo guardar.</Aviso>)

    const alerta = screen.getByRole('alert')
    expect(alerta).toHaveFocus()
    expect(desplazar).toHaveBeenCalledTimes(1)
    expect(desplazar.mock.contexts[0]).toBe(alerta)
  })

  it('el foco se ve con un solo borde discreto del color del recuadro, sin el contorno doble (observación 19)', () => {
    render(<Aviso tono="error">No se pudo guardar.</Aviso>)

    const clases = screen.getByRole('alert').className
    expect(clases).toContain('focus-visible:outline-1')
    expect(clases).toContain('focus-visible:outline-offset-0')
    expect(clases).toContain('focus-visible:outline-lacre')
    expect(clases).not.toContain('outline-offset-2')
    expect(clases).not.toContain('outline-tinta-sepia')
  })

  it('se puede enfocar por programa pero no entra en el orden del teclado (tabindex -1)', () => {
    render(<Aviso tono="error">Error.</Aviso>)
    expect(screen.getByRole('alert')).toHaveAttribute('tabindex', '-1')
  })

  it('un error que aparece después de montada la pantalla también recibe el foco', () => {
    const { rerender } = render(<div>{null}</div>)
    expect(desplazar).not.toHaveBeenCalled()

    rerender(
      <div>
        <Aviso tono="error">Falló.</Aviso>
      </div>,
    )

    expect(screen.getByRole('alert')).toHaveFocus()
    expect(desplazar).toHaveBeenCalledTimes(1)
  })

  it('un éxito y una nota no roban el foco ni desplazan la pantalla', () => {
    render(
      <>
        <Aviso tono="exito">Guardado.</Aviso>
        <Aviso tono="nota">Aviso.</Aviso>
      </>,
    )

    expect(screen.getByRole('status')).not.toHaveFocus()
    expect(screen.getByRole('note')).not.toHaveFocus()
    expect(desplazar).not.toHaveBeenCalled()
  })

  it('un error con desplazamiento no disponible en el navegador solo recibe el foco', () => {
    Element.prototype.scrollIntoView = undefined as unknown as typeof Element.prototype.scrollIntoView
    render(<Aviso tono="error">Error.</Aviso>)
    expect(screen.getByRole('alert')).toHaveFocus()
  })
})
