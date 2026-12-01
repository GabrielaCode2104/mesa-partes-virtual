import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import type { components } from '../../../api/esquema'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { DialogoDeRestablecimiento } from './RestablecerSegundoFactor'

type Institucion = components['schemas']['InstitucionPlataforma']

const ID = '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b40'
const RESTABLECER = `POST /plataforma/instituciones/${ID}/administrador/restablecer-segundo-factor`
const REFERENCIA = 'Oficio 042-2026-DIR/IE.LA'

const INSTITUCION: Institucion = {
  id: ID,
  nombre: 'I.E. Demo Los Andes',
  tipo: 'publica',
  subdominio: 'losandes',
  estado: 'activa',
  colorInstitucional: '#1F4E79',
  tieneAdministrador: true,
}

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({ [RESTABLECER]: () => new Response(null, { status: 204 }), ...respuestas })
  const alTerminar = vi.fn<(mensaje: string) => void>()
  const alCerrar = vi.fn<() => void>()
  renderizar(<DialogoDeRestablecimiento institucion={INSTITUCION} cliente={api.cliente} alTerminar={alTerminar} alCerrar={alCerrar} />)
  return { api, alTerminar, alCerrar }
}

async function restablecer(referencia: string | null = REFERENCIA, confirmar = true) {
  const usuario = userEvent.setup()
  if (referencia !== null) await usuario.type(screen.getByLabelText('Referencia de la solicitud formal'), referencia)
  if (confirmar) await usuario.click(screen.getByRole('checkbox'))
  await usuario.click(screen.getByRole('button', { name: 'Restablecer segundo factor' }))
}

/** Pantalla 22 (T116, FR-040): la plataforma restablece el segundo factor del administrador con la referencia de la solicitud formal. */
describe('DialogoDeRestablecimiento', () => {
  it('nombra la institución, explica el alcance y avisa que la acción queda en la auditoría', () => {
    mostrar()

    expect(screen.getByRole('dialog', { name: 'Restablecer el segundo factor del administrador' })).toBeInTheDocument()
    expect(screen.getByText('I.E. Demo Los Andes')).toBeInTheDocument()
    expect(screen.getByText(/Usted no accede a datos de la institución/)).toBeInTheDocument()
    expect(screen.getByText(/queda registrada en la auditoría/)).toBeInTheDocument()
  })

  it('no se puede restablecer sin la referencia ni sin la confirmación explícita', async () => {
    const usuario = userEvent.setup()
    mostrar()
    const boton = screen.getByRole('button', { name: 'Restablecer segundo factor' })
    expect(boton).toBeDisabled()

    await usuario.type(screen.getByLabelText('Referencia de la solicitud formal'), REFERENCIA)
    expect(boton).toBeDisabled()

    await usuario.click(screen.getByRole('checkbox'))
    expect(boton).toBeEnabled()

    await usuario.clear(screen.getByLabelText('Referencia de la solicitud formal'))
    await usuario.type(screen.getByLabelText('Referencia de la solicitud formal'), '   ')
    expect(boton).toBeDisabled()
  })

  it('envía la referencia sin espacios en los extremos y avisa de lo que ocurrió', async () => {
    const { api, alTerminar } = mostrar()

    await restablecer(`  ${REFERENCIA} `)

    expect(await api.cuerpoDe(RESTABLECER)).toEqual({ referenciaSolicitud: REFERENCIA })
    await vi.waitFor(() => expect(alTerminar).toHaveBeenCalledTimes(1))
    expect(alTerminar.mock.calls[0]?.[0]).toContain('El administrador deberá configurarlo de nuevo en su siguiente inicio de sesión')
    expect(alTerminar.mock.calls[0]?.[0]).toContain('quedó registrada en la auditoría')
  })

  it('limita la referencia a 200 caracteres, como el contrato', () => {
    mostrar()

    expect(screen.getByLabelText('Referencia de la solicitud formal')).toHaveAttribute('maxlength', '200')
  })

  it('si el administrador no tiene el segundo factor activo lo explica dentro del diálogo y conserva lo escrito', async () => {
    const { alTerminar } = mostrar({ [RESTABLECER]: () => problema(422, 'sin_segundo_factor') })

    await restablecer()

    expect(await screen.findByRole('alert')).toHaveTextContent('La persona no tiene la verificación en dos pasos activa')
    expect(screen.getByLabelText('Referencia de la solicitud formal')).toHaveValue(REFERENCIA)
    expect(alTerminar).not.toHaveBeenCalled()
  })

  it('si la institución no existe o no tiene administrador dice qué hacer', async () => {
    mostrar({ [RESTABLECER]: () => problema(404, 'no_encontrado') })

    await restablecer()

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('No encontramos la institución o todavía no tiene administrador')
    expect(alerta).toHaveTextContent('reenvíe la invitación del primer administrador')
  })

  // T156 (P074): con varios administradores la plataforma no restablece; lo hace otro administrador desde su panel.
  it('si la institución tiene varios administradores explica que lo debe hacer otro administrador desde su panel', async () => {
    const { alTerminar } = mostrar({ [RESTABLECER]: () => problema(409, 'varios_administradores') })

    await restablecer()

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('otro administrador de la institución')
    expect(alerta).toHaveTextContent('desde su panel')
    expect(screen.getByLabelText('Referencia de la solicitud formal')).toHaveValue(REFERENCIA)
    expect(alTerminar).not.toHaveBeenCalled()
  })

  it('si la API rechaza la referencia lo indica junto al campo', async () => {
    mostrar({ [RESTABLECER]: () => problema(422, 'validacion') })

    await restablecer()

    expect(await screen.findByLabelText('Referencia de la solicitud formal')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByText('Indique la referencia de la solicitud formal de la institución.')).toBeInTheDocument()
  })

  it('con otro error muestra el mensaje con qué hacer', async () => {
    mostrar({ [RESTABLECER]: () => problema(429, 'demasiadas_solicitudes') })

    await restablecer()

    expect(await screen.findByRole('alert')).toHaveTextContent('Hizo demasiados intentos. Espere un momento e inténtelo de nuevo.')
  })

  it('mientras envía, el botón queda ocupado para evitar envíos dobles', async () => {
    const { api } = mostrar({ [RESTABLECER]: () => new Promise<Response>(() => undefined) })

    await restablecer()

    const boton = await screen.findByRole('button', { name: 'Restablecer segundo factor' })
    expect(boton).toBeDisabled()
    expect(boton).toHaveAttribute('aria-busy', 'true')
    expect(api.veces(RESTABLECER)).toBe(1)
  })

  it('Cancelar cierra el diálogo sin llamar a la API', async () => {
    const usuario = userEvent.setup()
    const { api, alCerrar } = mostrar()

    await usuario.click(screen.getByRole('button', { name: 'Cancelar' }))

    expect(alCerrar).toHaveBeenCalledTimes(1)
    expect(api.total()).toBe(0)
  })
})
