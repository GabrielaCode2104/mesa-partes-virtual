import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { CampoDeContrasena } from './CampoDeContrasena'

/*
 * RNF-15: todo campo de contraseña lleva un botón accesible para mostrar u ocultar lo escrito, independiente por campo.
 */

afterEach(() => {
  vi.restoreAllMocks()
})

function campo() {
  return screen.getByLabelText('Contraseña')
}

describe('CampoDeContrasena', () => {
  it('inicia con la contraseña oculta y el botón ofrece mostrarla', () => {
    render(<CampoDeContrasena etiqueta="Contraseña" autoComplete="current-password" />)

    expect(campo()).toHaveAttribute('type', 'password')
    const boton = screen.getByRole('button', { name: 'Mostrar contraseña' })
    expect(boton).toHaveAttribute('aria-pressed', 'false')
    expect(boton).toHaveAttribute('type', 'button')
  })

  it('al pulsar el botón muestra lo escrito y el nombre pasa a «Ocultar contraseña»', async () => {
    const usuario = userEvent.setup()
    render(<CampoDeContrasena etiqueta="Contraseña" autoComplete="current-password" />)

    await usuario.type(campo(), 'cuaderno verde 2026')
    await usuario.click(screen.getByRole('button', { name: 'Mostrar contraseña' }))

    expect(campo()).toHaveAttribute('type', 'text')
    const boton = screen.getByRole('button', { name: 'Ocultar contraseña' })
    expect(boton).toHaveAttribute('aria-pressed', 'true')
    expect(screen.queryByRole('button', { name: 'Mostrar contraseña' })).toBeNull()
  })

  it('al volver a pulsar vuelve a ocultarla y conserva el valor escrito', async () => {
    const usuario = userEvent.setup()
    render(<CampoDeContrasena etiqueta="Contraseña" autoComplete="current-password" />)

    await usuario.type(campo(), 'cuaderno verde 2026')
    await usuario.click(screen.getByRole('button', { name: 'Mostrar contraseña' }))
    await usuario.click(screen.getByRole('button', { name: 'Ocultar contraseña' }))

    expect(campo()).toHaveAttribute('type', 'password')
    expect(campo()).toHaveValue('cuaderno verde 2026')
  })

  it('se opera con el teclado: el botón recibe el foco con Tab y se activa con Enter y con espacio', async () => {
    const usuario = userEvent.setup()
    render(<CampoDeContrasena etiqueta="Contraseña" autoComplete="current-password" />)

    await usuario.tab()
    expect(campo()).toHaveFocus()
    await usuario.tab()
    const boton = screen.getByRole('button', { name: 'Mostrar contraseña' })
    expect(boton).toHaveFocus()

    await usuario.keyboard('{Enter}')
    expect(campo()).toHaveAttribute('type', 'text')

    await usuario.keyboard(' ')
    expect(campo()).toHaveAttribute('type', 'password')
  })

  it('el foco del botón es visible', () => {
    render(<CampoDeContrasena etiqueta="Contraseña" autoComplete="current-password" />)

    expect(screen.getByRole('button', { name: 'Mostrar contraseña' }).className).toContain('focus-visible:outline')
  })

  it('el icono es decorativo: el significado lo da el nombre del botón', () => {
    const { container } = render(<CampoDeContrasena etiqueta="Contraseña" autoComplete="current-password" />)

    expect(container.querySelector('button svg')).toHaveAttribute('aria-hidden', 'true')
  })

  it('cada campo tiene su propio botón: mostrar uno no muestra los demás', async () => {
    const usuario = userEvent.setup()
    render(
      <>
        <CampoDeContrasena etiqueta="Cree una contraseña" autoComplete="new-password" />
        <CampoDeContrasena etiqueta="Repita la contraseña" autoComplete="new-password" />
      </>,
    )

    const [botonDelPrimero] = screen.getAllByRole('button', { name: 'Mostrar contraseña' })
    await usuario.click(botonDelPrimero as HTMLElement)

    expect(screen.getByLabelText('Cree una contraseña')).toHaveAttribute('type', 'text')
    expect(screen.getByLabelText('Repita la contraseña')).toHaveAttribute('type', 'password')
    expect(screen.getAllByRole('button', { name: 'Mostrar contraseña' })).toHaveLength(1)
  })

  it.each(['new-password', 'current-password'] as const)('conserva el autocompletado %s tanto oculta como visible', async (autocompletado) => {
    const usuario = userEvent.setup()
    render(<CampoDeContrasena etiqueta="Contraseña" autoComplete={autocompletado} />)

    expect(campo()).toHaveAttribute('autocomplete', autocompletado)
    await usuario.click(screen.getByRole('button', { name: 'Mostrar contraseña' }))
    expect(campo()).toHaveAttribute('autocomplete', autocompletado)
  })

  it('el valor no sale del campo: no se guarda, no entra al nombre del botón y no se corrige ni se capitaliza', async () => {
    const usuario = userEvent.setup()
    const guardarEnLocal = vi.spyOn(Storage.prototype, 'setItem')
    const { container } = render(<CampoDeContrasena etiqueta="Contraseña" autoComplete="current-password" />)

    await usuario.type(campo(), 'secreto-de-prueba')
    await usuario.click(screen.getByRole('button', { name: 'Mostrar contraseña' }))

    expect(guardarEnLocal).not.toHaveBeenCalled()
    expect(container.innerHTML.replace(/value="[^"]*"/g, '')).not.toContain('secreto-de-prueba')
    expect(campo()).toHaveAttribute('spellcheck', 'false')
    expect(campo()).toHaveAttribute('autocapitalize', 'off')
    expect(campo()).toHaveAttribute('autocorrect', 'off')
    expect(window.location.href).not.toContain('secreto-de-prueba')
  })

  it('mantiene la etiqueta, la ayuda y el error del campo de formulario', () => {
    render(<CampoDeContrasena etiqueta="Contraseña" ayuda="Entre 12 y 128 caracteres." error="La contraseña no es segura." autoComplete="new-password" />)

    expect(campo()).toHaveAttribute('aria-invalid', 'true')
    expect(campo()).toHaveAccessibleDescription('Entre 12 y 128 caracteres. La contraseña no es segura.')
    expect(screen.getByRole('alert')).toHaveTextContent('La contraseña no es segura.')
  })

  it('recibe el nombre de lo que oculta y lo usa en los dos nombres del botón (T383, FR-290)', async () => {
    const usuario = userEvent.setup()
    render(<CampoDeContrasena etiqueta="Contraseña" autoComplete="new-password" queOculta="credencial" />)

    await usuario.click(screen.getByRole('button', { name: 'Mostrar credencial' }))

    expect(screen.getByRole('button', { name: 'Ocultar credencial' })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.queryByRole('button', { name: /contraseña/ })).toBeNull()
  })

  it('reenvía el ref y el nombre para react-hook-form', () => {
    const referencia = { current: null as HTMLInputElement | null }
    render(<CampoDeContrasena etiqueta="Contraseña" autoComplete="current-password" name="contrasena" ref={referencia} />)

    expect(referencia.current).toBe(campo())
    expect(campo()).toHaveAttribute('name', 'contrasena')
  })
})
