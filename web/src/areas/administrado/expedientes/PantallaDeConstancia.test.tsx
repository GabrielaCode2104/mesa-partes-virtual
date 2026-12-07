import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { ProveedorDeInstitucion } from '../../comun/ContextoDeInstitucion'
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
    expect(screen.getByText('01/12/2026, 10:00 a. m.')).toBeInTheDocument()
    expect(screen.getByText('ABCD-1234-EFGH')).toBeInTheDocument()
    expect(screen.getByText('ab'.repeat(32))).toBeInTheDocument()
  })

  it('«Imprimir» abre el diálogo de impresión del navegador', async () => {
    const imprimir = vi.spyOn(window, 'print').mockImplementation(() => undefined)
    mostrar()

    await userEvent.setup().click(await screen.findByRole('button', { name: 'Imprimir o guardar en PDF' }))

    expect(imprimir).toHaveBeenCalledOnce()
  })

  describe('hoja A4 en escritorio (T418, RNF-31 reglas 6 y 11)', () => {
    it('la constancia es una hoja blanca de 595 por 842 px, centrada, con sombra y sin el relleno de tarjeta', async () => {
      mostrar()

      const hoja = await screen.findByRole('article', { name: 'Constancia de presentación' })
      expect(hoja).toHaveClass('lg:w-[595px]', 'lg:min-h-[842px]', 'lg:self-center', 'bg-white')
    })

    it('la barra de arriba lleva «Volver al expediente» a la izquierda y el botón de imprimir a la derecha, sin ancho completo', async () => {
      mostrar({ [OBTENER]: () => Response.json({ ...CONSTANCIA, expedienteId: 'e1' }) })

      const volver = await screen.findByRole('link', { name: 'Volver al expediente' })
      expect(volver).toHaveAttribute('href', '/expedientes/e1')
      const imprimir = screen.getByRole('button', { name: 'Imprimir o guardar en PDF' })
      expect(volver.parentElement).toBe(imprimir.parentElement)
      expect(volver.compareDocumentPosition(imprimir) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
      expect(imprimir).toHaveClass('lg:w-auto')
      expect(imprimir.parentElement).toHaveClass('no-imprimir')
      // Ambos van antes de la hoja.
      const hoja = screen.getByRole('article', { name: 'Constancia de presentación' })
      expect(imprimir.compareDocumentPosition(hoja) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    })

    it('sin el expediente en la constancia el enlace de arriba lleva a la casilla', async () => {
      mostrar()

      expect(await screen.findByRole('link', { name: 'Volver a mi casilla' })).toHaveAttribute('href', '/casilla')
      expect(screen.queryByRole('link', { name: 'Volver al expediente' })).not.toBeInTheDocument()
    })

    it('el título va centrado en mayúsculas con espaciado y el número de expediente no se parte', async () => {
      mostrar()

      const titulo = await screen.findByRole('heading', { level: 1, name: 'Constancia de presentación' })
      expect(titulo).toHaveClass('uppercase', 'text-center', 'lg:tracking-[0.125em]')
      expect(screen.getByText('2026-000001')).toHaveClass('whitespace-nowrap')
    })

    it('el código de verificación va en una caja al pie con su etiqueta, y la huella y el aviso de datos personales se conservan', async () => {
      mostrar()

      const codigo = await screen.findByText('ABCD-1234-EFGH')
      const caja = codigo.closest('[data-caja="codigo"]')
      expect(caja).not.toBeNull()
      expect(caja).toHaveClass('border-[1.5px]', 'text-center')
      expect(within(caja as HTMLElement).getByText('Código de verificación')).toBeInTheDocument()
      const lista = screen.getByRole('article', { name: 'Constancia de presentación' }).querySelector('dl')!
      expect(lista).not.toContainElement(codigo)
      expect(screen.getByText('ab'.repeat(32))).toBeInTheDocument()
      expect(screen.getByText(/no lleva datos personales/)).toBeInTheDocument()
    })

    it('en la constancia de pago el número de operación no se parte', async () => {
      const pago = { monto: '15.00', aprobadoEn: '2026-12-03T20:27:00Z', medio: 'tarjeta', numeroOperacion: '1325987001' }
      mostrar({ [OBTENER]: () => Response.json({ ...CONSTANCIA, tipo: 'pago', pago }) })

      expect(await screen.findByText('1325987001')).toHaveClass('whitespace-nowrap')
    })

    it('la impresión no cambia de tamaño por la hoja de pantalla: sin altura mínima ni sombra al imprimir', () => {
      expect(hojaDeImpresion).toMatch(/\.constancia-imprimible\s*\{[^}]*min-height:\s*0/)
      expect(hojaDeImpresion).toMatch(/\.constancia-imprimible\s*\{[^}]*box-shadow:\s*none/)
    })
  })

  it('la hoja de impresión fija A4 y deja solo la constancia', async () => {
    mostrar()

    expect(await screen.findByRole('article', { name: 'Constancia de presentación' })).toHaveClass('constancia-imprimible')
    expect(hojaDeImpresion).toMatch(/@media print/)
    expect(hojaDeImpresion).toMatch(/@page\s*\{[^}]*size:\s*A4/)
    expect(hojaDeImpresion).toMatch(/\.no-imprimir\s*\{[^}]*display:\s*none/)
  })

  describe('impresión (T380, FR-288, observación 21)', () => {
    function mostrarConInstitucion(logotipoUrl: string | undefined) {
      const api = simularApi({
        [OBTENER]: () => Response.json(CONSTANCIA),
        'GET /institucion/actual': () =>
          Response.json({
            nombre: 'Colegio Los Andes',
            tipo: 'privada',
            subdominio: 'losandes',
            colorInstitucional: '#1F3A5F',
            ...(logotipoUrl === undefined ? {} : { logotipoUrl }),
            horario: [],
          }),
      })
      renderizar(
        <ProveedorDeInstitucion cliente={api.cliente}>
          <PantallaDeConstancia cliente={api.cliente} constanciaId="c1" />
        </ProveedorDeInstitucion>,
        { ruta: '/constancias/c1' },
      )
    }

    it('la constancia lleva arriba el logotipo de la institución, dentro de la hoja que se imprime', async () => {
      mostrarConInstitucion('/api/dev/logotipos/los-andes')

      const constancia = await screen.findByRole('article', { name: 'Constancia de presentación' })
      const escudo = await within(constancia).findByRole('img', { name: 'Escudo de Colegio Los Andes' })
      expect(escudo).toHaveAttribute('src', '/api/dev/logotipos/los-andes')
      // Va antes del título, arriba de la constancia.
      const titulo = within(constancia).getByRole('heading', { level: 1 })
      expect(escudo.compareDocumentPosition(titulo) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    })

    it('si la institución no tiene logotipo no sale una imagen rota', async () => {
      mostrarConInstitucion(undefined)

      const constancia = await screen.findByRole('article', { name: 'Constancia de presentación' })
      expect(within(constancia).queryByRole('img')).not.toBeInTheDocument()
    })

    it('sin el proveedor de la institución la constancia se muestra igual, sin logotipo', async () => {
      mostrar()

      const constancia = await screen.findByRole('article', { name: 'Constancia de presentación' })
      expect(within(constancia).queryByRole('img')).not.toBeInTheDocument()
    })

    it('la hoja usa márgenes propios: @page sin margen, que es lo que quita los encabezados y pies del navegador', () => {
      expect(hojaDeImpresion).toMatch(/@page\s*\{[^}]*margin:\s*0\s*;/)
      expect(hojaDeImpresion).not.toMatch(/@page\s*\{[^}]*margin:\s*[1-9]/)
    })

    it('el margen de la hoja lo da el relleno de la constancia, en milímetros', () => {
      expect(hojaDeImpresion).toMatch(/\.constancia-imprimible\s*\{[^}]*padding:\s*\d+mm/)
    })

    it('el logotipo se ve en la hoja impresa con un tamaño acotado', () => {
      expect(hojaDeImpresion).toMatch(/\.constancia-imprimible\s+\.escudo\s*\{[^}]*max-height:\s*\d+mm/)
    })
  })

  it('la constancia de pago muestra monto, fecha y hora, medio, operación y que no reemplaza la boleta (FR-283)', async () => {
    const pago = { monto: '15.00', aprobadoEn: '2026-12-03T20:27:00Z', medio: 'dinero_en_cuenta', numeroOperacion: '987654321' }
    mostrar({ [OBTENER]: () => Response.json({ ...CONSTANCIA, tipo: 'pago', pago }) })

    const constancia = await screen.findByRole('article', { name: 'Constancia de pago' })
    expect(constancia).toHaveTextContent('S/ 15.00')
    expect(constancia).toHaveTextContent('03/12/2026, 3:27 p. m.')
    expect(constancia).not.toHaveTextContent(' a las ')
    expect(constancia).toHaveTextContent('Dinero en cuenta de Mercado Pago')
    expect(constancia).toHaveTextContent('987654321')
    expect(constancia).toHaveTextContent('Esta constancia no reemplaza la boleta o el recibo de la institución.')
    expect(constancia).not.toHaveTextContent(/comprobante|dinero_en_cuenta/i)
  })

  it('una constancia que no es de pago no muestra datos de pago ni la línea de la boleta', async () => {
    mostrar()

    await screen.findByRole('article', { name: 'Constancia de presentación' })
    expect(screen.queryByText(/Medio de pago/)).not.toBeInTheDocument()
    expect(screen.queryByText(/no reemplaza la boleta/)).not.toBeInTheDocument()
  })

  // ---------- T409 (enmienda 20, FR-250, FR-294): constancia de notificación ----------

  it('la constancia de notificación dice cuándo surte efecto y que se depositó fuera del horario si es posterior', async () => {
    mostrar({
      [OBTENER]: () =>
        Response.json({ ...CONSTANCIA, tipo: 'notificacion', emitidaEn: '2026-12-01T12:00:00Z', surteEfectoEn: '2026-12-01T13:00:00Z' }),
    })

    const constancia = await screen.findByRole('article', { name: 'Constancia de notificación' })
    expect(constancia).toHaveTextContent('Surte efecto el')
    expect(constancia).toHaveTextContent('01/12/2026, 8:00 a. m.')
    expect(constancia).not.toHaveTextContent(' a las ')
    expect(constancia).toHaveTextContent(
      'Se depositó fuera del horario de atención y surte efecto a primera hora del siguiente día hábil.',
    )
  })

  it('depositada dentro del horario surte efecto en el instante y no menciona el horario de atención', async () => {
    const instante = '2026-12-01T15:00:00Z'
    mostrar({ [OBTENER]: () => Response.json({ ...CONSTANCIA, tipo: 'notificacion', emitidaEn: instante, surteEfectoEn: instante }) })

    const constancia = await screen.findByRole('article', { name: 'Constancia de notificación' })
    expect(constancia).toHaveTextContent('Surte efecto el')
    expect(constancia).not.toHaveTextContent(/horario de atención/)
  })

  it('T446: la constancia de notificación de la respuesta no lleva la decisión ni datos personales y vuelve al expediente', async () => {
    const instante = '2026-12-04T16:42:00Z'
    mostrar({
      [OBTENER]: () =>
        Response.json({ ...CONSTANCIA, tipo: 'notificacion', expedienteId: 'e102', numeroExpediente: '2026-000102', emitidaEn: instante, surteEfectoEn: instante }),
    })

    const constancia = await screen.findByRole('article', { name: 'Constancia de notificación' })
    expect(constancia).toHaveTextContent('2026-000102')
    expect(constancia).toHaveTextContent('04/12/2026, 11:42 a. m.')
    expect(constancia).toHaveTextContent('ABCD-1234-EFGH')
    expect(constancia).not.toHaveTextContent(/aprobad|denegad|motivo/i)
    expect(constancia).not.toHaveTextContent(/DNI|@/)
    expect(screen.getByRole('link', { name: 'Volver al expediente' })).toHaveAttribute('href', '/expedientes/e102')
  })

  it('una constancia que no es de notificación no dice cuándo surte efecto', async () => {
    mostrar()

    await screen.findByRole('article', { name: 'Constancia de presentación' })
    expect(screen.queryByText(/Surte efecto/)).not.toBeInTheDocument()
  })

  it('una constancia ajena o inexistente se informa sin detalles', async () => {
    mostrar({ [OBTENER]: () => problema(404, 'no_encontrado') })

    expect(await screen.findByRole('heading', { name: 'No encontramos esta constancia' })).toBeInTheDocument()
  })
})
