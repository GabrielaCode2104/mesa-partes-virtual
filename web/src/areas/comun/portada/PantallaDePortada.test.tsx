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

  it('promete el aviso a su correo, sin el celular (enmienda 30)', async () => {
    mostrar()

    expect(
      await screen.findByText('Cree su casilla electrónica para recibir las respuestas de la institución, con su constancia y un aviso a su correo.'),
    ).toBeInTheDocument()
    expect(screen.queryByText(/celular/i)).not.toBeInTheDocument()
  })

  it('ofrece crear la casilla e ingresar (el registro ya existe, T098)', async () => {
    mostrar()

    expect(await screen.findByRole('link', { name: 'Crear mi casilla' })).toHaveAttribute('href', '/registro')
    expect(screen.getByRole('link', { name: 'Ingresar' })).toHaveAttribute('href', '/ingresar')
  })

  it('ofrece «Ver trámites» hacia el catálogo público (pantalla 37, T234) y oculta expedientes y asistente virtual', async () => {
    mostrar()
    await screen.findByRole('heading', { level: 1 })

    expect(screen.getByRole('link', { name: 'Ver trámites' })).toHaveAttribute('href', '/tramites')
    expect(screen.queryByText(/expediente/i)).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /asistente/i })).not.toBeInTheDocument()
    expect(screen.queryByText(/asistente/i)).not.toBeInTheDocument()
  })

  it('muestra el logotipo cuando la institución lo tiene', async () => {
    mostrar({ ...INSTITUCION, logotipoUrl: 'https://static.mesadepartesvirtual.win/logo.png' })

    const logotipo = await screen.findByRole('img', { name: 'Logotipo de Colegio Los Andes' })
    expect(logotipo).toHaveAttribute('src', 'https://static.mesadepartesvirtual.win/logo.png')
  })

  it('en desarrollo el logotipo es una URL del mismo origen que pasa por el Worker (P060)', async () => {
    const url = '/api/dev/logotipos/instituciones/01a21a49-0679-7828-8f53-ee77685f1242/logotipo/ff67e280bb66391762cb0d8a61e386d1c8d2ef2a48a2f955e3ea2f10948906d8.png'
    mostrar({ ...INSTITUCION, logotipoUrl: url })

    const logotipo = await screen.findByRole('img', { name: 'Logotipo de Colegio Los Andes' })
    expect(logotipo).toHaveAttribute('src', url)
  })

  it('muestra el horario de atención agrupado, con los dos tramos del día unidos con «y» (T174)', async () => {
    const tramos = [1, 2, 3, 4, 5].flatMap((diaSemana) => [
      { diaSemana, horaApertura: '08:00', horaCierre: '13:00' },
      { diaSemana, horaApertura: '14:00', horaCierre: '17:00' },
    ])
    mostrar({ ...INSTITUCION, horario: [...tramos, { diaSemana: 6, horaApertura: '09:00', horaCierre: '12:00' }] })

    expect(await screen.findByText('Lunes a viernes: 8:00 a. m. a 1:00 p. m. y 2:00 p. m. a 5:00 p. m.')).toBeInTheDocument()
    expect(screen.getByText('Sábado: 9:00 a. m. a 12:00 p. m.')).toBeInTheDocument()
    expect(screen.getByText('Horario de atención')).toBeInTheDocument()
  })

  it.each([
    ['con el horario vacío', { horario: [] }],
    ['sin el campo del horario', {}],
  ])('no muestra la línea del horario %s', async (_caso, extra) => {
    mostrar({ ...INSTITUCION, ...extra })
    await screen.findByRole('heading', { level: 1 })

    expect(screen.queryByText('Horario de atención')).not.toBeInTheDocument()
    expect(screen.queryByText(/a 17:00|\d:00 a /)).not.toBeInTheDocument()
  })

  it('sin logotipo muestra las iniciales como adorno, sin que las lea el lector de pantalla', async () => {
    mostrar()

    const adorno = (await screen.findByText('CL')).closest('[aria-hidden="true"]')
    expect(adorno).not.toBeNull()
  })
})
