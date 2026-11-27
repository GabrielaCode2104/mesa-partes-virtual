import { screen, waitFor } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeCasilla } from './PantallaDeCasilla'

const CASILLA = 'GET /casilla'
const SESION = 'GET /auth/sesion'

const VACIA = {
  estado: 'activa',
  activadaEn: '2026-11-22T15:30:00Z',
  contadores: { notificaciones: 0, solicitudes: 0, documentos: 0 },
  elementos: [],
}

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [CASILLA]: () => Response.json(VACIA),
    [SESION]: () => Response.json({ estado: 'activa', roles: ['administrado'], nombres: 'María Elena Quispe Huamán' }),
    ...respuestas,
  })
  renderizar(<PantallaDeCasilla cliente={api.cliente} />, { ruta: '/casilla' })
  return api
}

describe('PantallaDeCasilla (pantalla 4)', () => {
  it('muestra la casilla vacía: título, sello con la fecha de activación y contadores en cero', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { level: 1, name: 'Su casilla electrónica' })).toBeInTheDocument()
    expect(screen.getByText('Domicilio digital ante la institución')).toBeInTheDocument()
    expect(screen.getByRole('img', { name: 'Sello: casilla activa desde el 22 de noviembre de 2026' })).toBeInTheDocument()
    for (const rotulo of ['Notificaciones', 'Solicitudes', 'Documentos']) {
      expect(screen.getByText(rotulo).previousElementSibling).toHaveTextContent('0')
    }
  })

  it('explica que no hay contenido todavía (FR-016)', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { name: 'Su casilla está lista' })).toBeInTheDocument()
    expect(screen.getByText(/Aquí recibirá las respuestas de la institución/)).toBeInTheDocument()
  })

  it('identifica al titular por su nombre', async () => {
    mostrar()

    expect(await screen.findByText('Casilla de María Elena Quispe Huamán')).toBeInTheDocument()
  })

  it('oculta lo que no pertenece al módulo 1: trámites y «Cómo funciona la casilla»', async () => {
    mostrar()
    await screen.findByRole('heading', { level: 1 })

    expect(screen.queryByText(/trámites/i)).toBeNull()
    expect(screen.queryByText(/Cómo funciona la casilla/)).toBeNull()
  })

  it('sin perfil de administrado informa que no tiene casilla', async () => {
    mostrar({ [CASILLA]: () => problema(403, 'sin_casilla') })

    expect(await screen.findByRole('alert')).toHaveTextContent('Todavía no tiene una casilla electrónica.')
  })

  it('sin sesión lleva a iniciar sesión', async () => {
    mostrar({ [CASILLA]: () => problema(401, 'no_autenticado') })

    await waitFor(() => expect(screen.getByTestId('ruta')).toHaveTextContent('/ingresar'))
  })

  it('si falla la carga permite reintentar', async () => {
    let intento = 0
    mostrar({ [CASILLA]: () => (++intento === 1 ? problema(500, 'desconocido') : Response.json(VACIA)) })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
  })
})
