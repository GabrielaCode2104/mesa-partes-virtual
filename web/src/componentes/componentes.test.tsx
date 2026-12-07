import { readdirSync, readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { describe, expect, it, vi } from 'vitest'
import {
  Boton,
  CampoDeFormulario,
  EncabezadoInstitucional,
  EstadoVacio,
  Filete,
  NavegacionInferior,
  Sello,
  Tarjeta,
} from '.'

describe('Sello', () => {
  it('siempre lleva texto y usa la clase del tono', () => {
    render(<Sello tono="aviso">Rechazado</Sello>)
    const sello = screen.getByText('Rechazado')
    expect(sello).toHaveClass('sello', 'sello-aviso')
  })

  it('por defecto es positivo', () => {
    render(<Sello>Activa</Sello>)
    expect(screen.getByText('Activa')).toHaveClass('sello-positivo')
  })

  it('T425: no parte su texto en dos líneas en ningún tono (RNF-31, regla 11)', () => {
    render(
      <>
        <Sello>Pendiente de configurar</Sello>
        <Sello tono="aviso">De baja</Sello>
      </>,
    )
    expect(screen.getByText('Pendiente de configurar')).toHaveClass('whitespace-nowrap')
    expect(screen.getByText('De baja')).toHaveClass('whitespace-nowrap')
  })

  it('T425: ninguna pantalla le pasa whitespace-nowrap, porque ya lo trae el componente', () => {
    const pantallas = resolve(process.cwd(), 'src/areas')
    const archivos = (carpeta: string): string[] =>
      readdirSync(carpeta, { withFileTypes: true }).flatMap((entrada) => {
        const ruta = resolve(carpeta, entrada.name)
        return entrada.isDirectory() ? archivos(ruta) : /\.tsx$/.test(entrada.name) && !/\.test\.tsx$/.test(entrada.name) ? [ruta] : []
      })
    const conclase = archivos(pantallas).filter((ruta) => /<Sello[^>]*whitespace-nowrap/.test(readFileSync(ruta, 'utf8')))
    expect(conclase).toEqual([])
  })
})

describe('Filete', () => {
  it('es decorativo: se oculta a los lectores de pantalla', () => {
    const { container } = render(<Filete />)
    const filete = container.querySelector('hr')
    expect(filete).toHaveClass('filete')
    expect(filete).toHaveAttribute('aria-hidden', 'true')
  })
})

describe('Boton', () => {
  it('es un botón de tipo button por defecto y responde al clic', async () => {
    const alHacerClic = vi.fn()
    render(<Boton onClick={alHacerClic}>Continuar</Boton>)

    const boton = screen.getByRole('button', { name: 'Continuar' })
    expect(boton).toHaveAttribute('type', 'button')
    await userEvent.click(boton)
    expect(alHacerClic).toHaveBeenCalledOnce()
  })

  it('en estado de carga se deshabilita, se marca como ocupado y no responde al clic', async () => {
    const alHacerClic = vi.fn()
    render(
      <Boton cargando onClick={alHacerClic}>
        Enviar
      </Boton>,
    )

    const boton = screen.getByRole('button', { name: 'Enviar' })
    expect(boton).toBeDisabled()
    expect(boton).toHaveAttribute('aria-busy', 'true')
    await userEvent.click(boton)
    expect(alHacerClic).not.toHaveBeenCalled()
  })

  it('puede renderizar un enlace con el estilo del botón', () => {
    render(
      <Boton asChild variante="secundario">
        <a href="/ingresar">Ingresar</a>
      </Boton>,
    )

    const enlace = screen.getByRole('link', { name: 'Ingresar' })
    expect(enlace).toHaveAttribute('href', '/ingresar')
    expect(enlace).toHaveClass('border-tinta-sepia')
  })

  it('tiene un alto táctil mínimo de 44 px', () => {
    render(<Boton>Aceptar</Boton>)
    expect(screen.getByRole('button')).toHaveClass('min-h-11')
  })
})

describe('CampoDeFormulario', () => {
  it('asocia la etiqueta con el campo', () => {
    render(<CampoDeFormulario etiqueta="DNI" />)
    expect(screen.getByLabelText('DNI')).toBeInstanceOf(HTMLInputElement)
  })

  it('enlaza la ayuda y el error con el campo y lo marca como inválido', () => {
    render(<CampoDeFormulario etiqueta="Celular" ayuda="9 dígitos, empieza con 9" error="El celular no es válido." />)

    const campo = screen.getByLabelText('Celular')
    expect(campo).toHaveAttribute('aria-invalid', 'true')
    expect(campo).toHaveAccessibleDescription('9 dígitos, empieza con 9 El celular no es válido.')
    expect(screen.getByRole('alert')).toHaveTextContent('El celular no es válido.')
  })

  it('sin error no marca el campo como inválido ni agrega alertas', () => {
    render(<CampoDeFormulario etiqueta="Correo" />)

    expect(screen.getByLabelText('Correo')).not.toHaveAttribute('aria-invalid')
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('reenvía las propiedades del input (compatible con react-hook-form)', async () => {
    const alCambiar = vi.fn()
    render(<CampoDeFormulario etiqueta="Nombres" name="nombres" autoComplete="name" onChange={alCambiar} />)

    const campo = screen.getByLabelText('Nombres')
    expect(campo).toHaveAttribute('name', 'nombres')
    expect(campo).toHaveAttribute('autocomplete', 'name')
    await userEvent.type(campo, 'Ana')
    expect(alCambiar).toHaveBeenCalled()
  })

  it('dos campos tienen identificadores distintos', () => {
    render(
      <>
        <CampoDeFormulario etiqueta="Uno" />
        <CampoDeFormulario etiqueta="Dos" />
      </>,
    )
    expect(screen.getByLabelText('Uno').id).not.toBe(screen.getByLabelText('Dos').id)
  })
})

describe('Tarjeta', () => {
  it('con título es una región con nombre', () => {
    render(<Tarjeta titulo="Mis datos">Contenido</Tarjeta>)
    expect(screen.getByRole('region', { name: 'Mis datos' })).toHaveTextContent('Contenido')
  })

  it('sin título no es una región', () => {
    render(<Tarjeta>Contenido</Tarjeta>)
    expect(screen.queryByRole('region')).toBeNull()
  })
})

describe('EncabezadoInstitucional', () => {
  it('muestra el nombre y el logotipo con texto alternativo', () => {
    render(<EncabezadoInstitucional nombre="Colegio Los Andes" logotipoUrl="https://ejemplo.pe/logo.png" />)

    expect(screen.getByText('Colegio Los Andes')).toBeInTheDocument()
    expect(screen.getByRole('img', { name: 'Logotipo de Colegio Los Andes' })).toHaveAttribute(
      'src',
      'https://ejemplo.pe/logo.png',
    )
  })

  it('sin logotipo muestra solo el nombre', () => {
    render(<EncabezadoInstitucional nombre="Colegio Los Andes" />)
    expect(screen.queryByRole('img')).toBeNull()
  })

  /** RNF-17 (T154): un nombre largo no rompe el encabezado. */
  describe('con un nombre largo (RNF-17)', () => {
    const LARGO = 'I.E. José Abelardo Quiñones Gonzales'

    it('el nombre ocupa como máximo dos líneas y conserva el nombre completo en title y en el texto', () => {
      render(<EncabezadoInstitucional nombre={LARGO} />)

      const nombre = screen.getByText(LARGO)
      expect(nombre).toHaveClass('line-clamp-2')
      expect(nombre).toHaveClass('min-w-0')
      expect(nombre).toHaveAttribute('title', LARGO)
    })

    it('el logotipo tiene tamaño fijo: no se encoge', () => {
      render(<EncabezadoInstitucional nombre={LARGO} logotipoUrl="https://ejemplo.pe/logo.png" />)
      expect(screen.getByRole('img')).toHaveClass('size-12', 'shrink-0')
    })

    it('las acciones no se encogen ni se parten, y todo se alinea al centro vertical', () => {
      render(<EncabezadoInstitucional nombre={LARGO} acciones={<button type="button">Salir</button>} />)

      const acciones = screen.getByRole('button', { name: 'Salir' }).parentElement
      expect(acciones).toHaveClass('shrink-0', 'whitespace-nowrap')
      expect(screen.getByRole('banner')).toHaveClass('items-center')
    })
  })
})

describe('NavegacionInferior', () => {
  const elementos = [
    { etiqueta: 'Casilla', ruta: '/casilla' },
    { etiqueta: 'Mi cuenta', ruta: '/cuenta' },
  ]

  it('es una navegación con nombre, con texto en cada elemento', () => {
    render(
      <MemoryRouter initialEntries={['/casilla']}>
        <NavegacionInferior elementos={elementos} />
      </MemoryRouter>,
    )

    const navegacion = screen.getByRole('navigation', { name: 'Navegación principal' })
    expect(navegacion).toHaveTextContent('Casilla')
    expect(navegacion).toHaveTextContent('Mi cuenta')
  })

  it('marca como actual solo el elemento de la ruta activa', () => {
    render(
      <MemoryRouter initialEntries={['/cuenta']}>
        <NavegacionInferior elementos={elementos} />
      </MemoryRouter>,
    )

    expect(screen.getByRole('link', { name: 'Mi cuenta' })).toHaveAttribute('aria-current', 'page')
    expect(screen.getByRole('link', { name: 'Casilla' })).not.toHaveAttribute('aria-current')
  })
})

describe('EstadoVacio', () => {
  it('muestra el título, la descripción y la acción', () => {
    render(
      <EstadoVacio
        titulo="Aún no tiene notificaciones"
        descripcion="Cuando la institución le escriba, lo verá aquí."
        accion={<Boton>Actualizar</Boton>}
      />,
    )

    expect(screen.getByText('Aún no tiene notificaciones')).toBeInTheDocument()
    expect(screen.getByText('Cuando la institución le escriba, lo verá aquí.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Actualizar' })).toBeInTheDocument()
  })

  it('el icono es decorativo', () => {
    const { container } = render(<EstadoVacio titulo="Vacío" icono={<svg data-testid="icono" />} />)
    expect(container.querySelector('[aria-hidden="true"]')).toContainElement(screen.getByTestId('icono'))
  })
})
