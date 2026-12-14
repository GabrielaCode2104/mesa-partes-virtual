import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { MemoryRouter } from 'react-router'
import { describe, expect, it, vi } from 'vitest'
import { Boton, EnlaceDeNavegacion } from '.'

/** T501 (RNF-32, FR-325, principio VII): el botón compartido de las acciones. */
describe('Boton compartido', () => {
  it('tiene las variantes principal, secundario y devolución, y las tres miden 44 px o más', () => {
    render(
      <>
        <Boton variante="principal">Dar visto bueno y derivar</Boton>
        <Boton variante="secundario">Ver detalle</Boton>
        <Boton variante="devolucion">Devolver al área anterior</Boton>
      </>,
    )
    for (const nombre of ['Dar visto bueno y derivar', 'Ver detalle', 'Devolver al área anterior']) {
      expect(screen.getByRole('button', { name: nombre })).toHaveClass('min-h-11')
    }
    expect(screen.getByRole('button', { name: 'Devolver al área anterior' })).toHaveClass('boton-devolucion')
    expect(screen.getByRole('button', { name: 'Dar visto bueno y derivar' })).not.toHaveClass('boton-devolucion')
  })

  it('muestra un foco visible', () => {
    render(<Boton>Aceptar</Boton>)
    expect(screen.getByRole('button', { name: 'Aceptar' }).className).toContain('focus-visible:outline-2')
  })

  it('un deshabilitado con razón la muestra visible y la enlaza con aria-describedby', () => {
    render(
      <Boton disabled razonDeshabilitado="La respuesta ya está firmada y no puede devolverse.">
        Devolver al área anterior
      </Boton>,
    )
    const boton = screen.getByRole('button', { name: 'Devolver al área anterior' })
    expect(boton).toBeDisabled()
    const razon = screen.getByText('La respuesta ya está firmada y no puede devolverse.')
    expect(razon).toBeVisible()
    expect(boton).toHaveAttribute('aria-describedby', razon.id)
  })

  it('una razón deshabilita el botón aunque no se pase disabled', () => {
    render(<Boton razonDeshabilitado="Falta el documento.">Enviar a aprobación</Boton>)
    expect(screen.getByRole('button', { name: 'Enviar a aprobación' })).toBeDisabled()
  })

  it('cargando evita el doble clic: un clic doble envía una sola solicitud', async () => {
    const enviar = vi.fn()
    function Formulario() {
      const [cargando, setCargando] = useState(false)
      return (
        <Boton
          cargando={cargando}
          onClick={() => {
            enviar()
            setCargando(true)
          }}
        >
          Notificar al administrado
        </Boton>
      )
    }
    render(<Formulario />)
    await userEvent.dblClick(screen.getByRole('button', { name: 'Notificar al administrado' }))
    expect(enviar).toHaveBeenCalledTimes(1)
    expect(screen.getByRole('button', { name: 'Notificar al administrado' })).toHaveAttribute('aria-busy', 'true')
  })

  it('un botón cargando ignora el clic aunque el padre no lo haya deshabilitado', async () => {
    const alHacerClic = vi.fn()
    render(
      <Boton cargando onClick={alHacerClic}>
        Guardar
      </Boton>,
    )
    await userEvent.click(screen.getByRole('button', { name: 'Guardar' }))
    expect(alHacerClic).not.toHaveBeenCalled()
  })

  it('asChild conserva la semántica de enlace de navegación', () => {
    render(
      <MemoryRouter>
        <Boton asChild variante="secundario">
          <a href="/personal/bandeja">Volver a la bandeja</a>
        </Boton>
      </MemoryRouter>,
    )
    const enlace = screen.getByRole('link', { name: 'Volver a la bandeja' })
    expect(enlace).toHaveAttribute('href', '/personal/bandeja')
    expect(screen.queryByRole('button')).toBeNull()
  })
})

describe('EnlaceDeNavegacion', () => {
  it('es un enlace subrayado que navega, para lo que no cambia un estado ni descarga', () => {
    render(
      <MemoryRouter>
        <EnlaceDeNavegacion to="/personal/expedientes/1">Ver el expediente</EnlaceDeNavegacion>
      </MemoryRouter>,
    )
    const enlace = screen.getByRole('link', { name: 'Ver el expediente' })
    expect(enlace).toHaveAttribute('href', '/personal/expedientes/1')
    expect(enlace).toHaveClass('underline')
  })
})
