import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { PantallaDeConstancia } from './PantallaDeConstancia'

// Como en `contraste.test.ts`: en las pruebas el CSS importado llega vacío, así que la hoja se lee del disco.
const hojaDeImpresion = readFileSync(resolve(process.cwd(), 'src/estilos/impresion.css'), 'utf8')

const OBTENER = 'GET /constancias/c1'

const CONSTANCIA = {
  id: 'c1',
  tipo: 'presentacion',
  numeroExpediente: '2026-000001',
  emitidaEn: '2026-12-01T15:00:00Z',
  institucion: 'Colegio Los Andes',
  detalle: 'Constancia de estudios',
  codigo: 'ABCD-1234-EFGH',
  huella: 'ab'.repeat(32),
}

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({ [OBTENER]: () => Response.json(CONSTANCIA), ...respuestas })
  renderizar(<PantallaDeConstancia cliente={api.cliente} constanciaId="c1" />, { ruta: '/constancias/c1' })
  return api
}

afterEach(() => vi.restoreAllMocks())

/** Pantalla 48 (T245, FR-211, FR-244, R-206, RNF-23): constancia con código de verificación, imprimible en A4. */
describe('PantallaDeConstancia (pantalla 48)', () => {
  it('mientras carga avisa con un estado ocupado', () => {
    mostrar({ [OBTENER]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true')
  })

  it('muestra el tipo, la institución, el número, el trámite, la fecha, el código y la huella', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { level: 1, name: 'Constancia de presentación' })).toBeInTheDocument()
    expect(screen.getByText('Colegio Los Andes')).toBeInTheDocument()
    expect(screen.getByText('2026-000001')).toBeInTheDocument()
    expect(screen.getByText('Constancia de estudios')).toBeInTheDocument()
    expect(screen.getByText(/1 de diciembre de 2026/)).toBeInTheDocument()
    expect(screen.getByText('ABCD-1234-EFGH')).toBeInTheDocument()
    expect(screen.getByText('ab'.repeat(32))).toBeInTheDocument()
  })

  it('«Imprimir» abre el diálogo de impresión del navegador', async () => {
    const imprimir = vi.spyOn(window, 'print').mockImplementation(() => undefined)
    mostrar()

    await userEvent.setup().click(await screen.findByRole('button', { name: 'Imprimir o guardar en PDF' }))

    expect(imprimir).toHaveBeenCalledOnce()
  })

  it('la hoja de impresión fija A4 y deja solo la constancia', async () => {
    mostrar()

    expect(await screen.findByRole('article', { name: 'Constancia de presentación' })).toHaveClass('constancia-imprimible')
    expect(hojaDeImpresion).toMatch(/@media print/)
    expect(hojaDeImpresion).toMatch(/@page\s*\{[^}]*size:\s*A4/)
    expect(hojaDeImpresion).toMatch(/\.no-imprimir\s*\{[^}]*display:\s*none/)
  })

  it('una constancia ajena o inexistente se informa sin detalles', async () => {
    mostrar({ [OBTENER]: () => problema(404, 'no_encontrado') })

    expect(await screen.findByRole('heading', { name: 'No encontramos esta constancia' })).toBeInTheDocument()
  })
})
