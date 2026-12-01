import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { Dialogo } from './Dialogo'

function mostrar(alCerrar = vi.fn()) {
  return render(
    <Dialogo titulo="Desactivar institución" alCerrar={alCerrar}>
      <button type="button">Primero</button>
      <button type="button">Último</button>
    </Dialogo>,
  )
}

describe('Dialogo', () => {
  it('es un diálogo modal con el título como nombre accesible', () => {
    mostrar()

    const dialogo = screen.getByRole('dialog', { name: 'Desactivar institución' })
    expect(dialogo).toHaveAttribute('aria-modal', 'true')
  })

  it('al abrirse lleva el foco al primer elemento enfocable', () => {
    mostrar()
    expect(screen.getByRole('button', { name: 'Primero' })).toHaveFocus()
  })

  it('Escape lo cierra', async () => {
    const alCerrar = vi.fn()
    mostrar(alCerrar)

    await userEvent.keyboard('{Escape}')

    expect(alCerrar).toHaveBeenCalledOnce()
  })

  it('el foco no sale del diálogo: Tab recorre y vuelve al primero, Mayús+Tab va al último', async () => {
    mostrar()
    const usuario = userEvent.setup()

    await usuario.tab()
    expect(screen.getByRole('button', { name: 'Último' })).toHaveFocus()
    await usuario.tab()
    expect(screen.getByRole('button', { name: 'Primero' })).toHaveFocus()
    await usuario.tab({ shift: true })
    expect(screen.getByRole('button', { name: 'Último' })).toHaveFocus()
  })

  it('al cerrarse devuelve el foco al elemento que lo abrió', () => {
    const origen = document.createElement('button')
    document.body.append(origen)
    origen.focus()

    const { unmount } = mostrar()
    expect(origen).not.toHaveFocus()
    unmount()

    expect(origen).toHaveFocus()
    origen.remove()
  })
})
