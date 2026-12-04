import { render, screen } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { describe, expect, it } from 'vitest'
import { simularApi } from '../../pruebas/ayudas'
import { ProveedorDeInstitucion, useAvisosPorSms } from './ContextoDeInstitucion'
import { porCorreoYSms } from './avisosPorSms'

/*
 * T379 (FR-287, observación 20): los textos para el administrado mencionan el SMS solo si el despliegue activa los avisos por SMS,
 * que `GET /institucion/actual` informa en `avisosPorSms`. Sin ese dato, o mientras carga, no se menciona.
 */

const INSTITUCION = { nombre: 'Colegio Los Andes', tipo: 'privada', subdominio: 'losandes', colorInstitucional: '#1F3A5F', horario: [] }

function Indicador() {
  return <p>{useAvisosPorSms() ? 'con SMS' : 'sin SMS'}</p>
}

function mostrar(institucion: object | undefined) {
  const api = simularApi({
    'GET /institucion/actual': () => (institucion === undefined ? new Response('{}', { status: 500 }) : Response.json(institucion)),
  })
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ProveedorDeInstitucion cliente={api.cliente}>
        <Indicador />
      </ProveedorDeInstitucion>
    </QueryClientProvider>,
  )
}

describe('useAvisosPorSms', () => {
  it('fuera del proveedor de la institución no hay avisos por SMS', () => {
    render(<Indicador />)

    expect(screen.getByText('sin SMS')).toBeInTheDocument()
  })

  it('con avisosPorSms verdadero hay avisos por SMS', async () => {
    mostrar({ ...INSTITUCION, avisosPorSms: true })

    expect(await screen.findByText('con SMS')).toBeInTheDocument()
  })

  it('con avisosPorSms falso no los hay', async () => {
    mostrar({ ...INSTITUCION, avisosPorSms: false })

    await screen.findByText('sin SMS')
    expect(screen.queryByText('con SMS')).not.toBeInTheDocument()
  })

  it('si la respuesta no trae avisosPorSms no los hay', async () => {
    mostrar(INSTITUCION)

    await screen.findByText('sin SMS')
    expect(screen.queryByText('con SMS')).not.toBeInTheDocument()
  })

  it('si la institución no carga no los hay', async () => {
    mostrar(undefined)

    expect(await screen.findByText('sin SMS')).toBeInTheDocument()
  })
})

describe('porCorreoYSms', () => {
  it('con SMS dice «por correo y SMS»', () => {
    expect(porCorreoYSms(true)).toBe('por correo y SMS')
  })

  it('sin SMS dice solo «por correo»', () => {
    expect(porCorreoYSms(false)).toBe('por correo')
  })
})
