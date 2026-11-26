import { screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { renderizar, simularApi } from '../../../pruebas/ayudas'
import { ProveedorDeInstitucion } from '../ContextoDeInstitucion'
import { iniciales, PantallaDePortada } from './PantallaDePortada'

const INSTITUCION = { nombre: 'Colegio Los Andes', tipo: 'privada', subdominio: 'losandes', colorInstitucional: '#1F4E79' }

function mostrar(institucion: Record<string, unknown> = INSTITUCION) {
  const api = simularApi({ 'GET /institucion/actual': () => Response.json(institucion) })
  renderizar(
    <ProveedorDeInstitucion cliente={api.cliente}>
      <PantallaDePortada />
    </ProveedorDeInstitucion>,
  )
}

describe('iniciales', () => {
  it.each([
    ['Colegio Los Andes', 'CL'],
    ['I.E. Demo Los Andes', 'DL'],
    ['Wari', 'W'],
    ['', ''],
  ])('%j se abrevia %j', (nombre, esperado) => {
    expect(iniciales(nombre)).toBe(esperado)
  })
})

describe('PantallaDePortada', () => {
  it('presenta la institución con su nombre como encabezado principal', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { level: 1, name: 'Colegio Los Andes' })).toBeInTheDocument()
    expect(screen.getByText('MESA DE PARTES VIRTUAL')).toBeInTheDocument()
  })

  it('ofrece ingresar y no ofrece crear la casilla mientras su pantalla no exista', async () => {
    mostrar()

    expect(await screen.findByRole('link', { name: 'Ingresar' })).toHaveAttribute('href', '/ingresar')
    expect(screen.queryByRole('link', { name: 'Crear mi casilla' })).toBeNull()
  })

  it('oculta lo que no pertenece al módulo 1: trámites, expedientes y asistente virtual', async () => {
    mostrar()
    await screen.findByRole('heading', { level: 1 })

    expect(screen.queryByText(/trámite/i)).not.toBeInTheDocument()
    expect(screen.queryByText(/expediente/i)).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /asistente/i })).not.toBeInTheDocument()
    expect(screen.queryByText(/asistente/i)).not.toBeInTheDocument()
  })

  it('muestra el logotipo cuando la institución lo tiene', async () => {
    mostrar({ ...INSTITUCION, logotipoUrl: 'https://static.mesadepartesvirtual.win/logo.png' })

    const logotipo = await screen.findByRole('img', { name: 'Logotipo de Colegio Los Andes' })
    expect(logotipo).toHaveAttribute('src', 'https://static.mesadepartesvirtual.win/logo.png')
  })

  it('sin logotipo muestra las iniciales como adorno, sin que las lea el lector de pantalla', async () => {
    mostrar()

    const adorno = (await screen.findByText('CL')).closest('[aria-hidden="true"]')
    expect(adorno).not.toBeNull()
  })
})
