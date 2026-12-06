import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { expedienteDeGestion, REQUISITO_CARTA, REQUISITO_RELACION, REQUISITO_SOLICITUD } from '../datosDePrueba'
import { PantallaDeObservar } from './PantallaDeObservar'

const OBTENER = 'GET /gestion/expedientes/e1'
const OBSERVAR = 'POST /gestion/expedientes/e1/observar'

const RELACION = 'Relación con el estudiante verificada con los registros de la institución'

function mostrar(ruta = '/institucion/expedientes/e1/observar', expediente: () => object = () => expedienteDeGestion(), respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({
    [OBTENER]: () => Response.json(expediente()),
    [OBSERVAR]: () => Response.json(expedienteDeGestion({ estado: 'observado', version: 2, plazoSuspendido: true })),
    ...respuestas,
  })
  renderizar(<PantallaDeObservar cliente={api.cliente} expedienteId="e1" />, { ruta })
  return api
}

/** Pantalla 56 (T292, FR-231, FR-232, FR-238, FR-263, FR-266): observar el expediente. */
describe('PantallaDeObservar (pantalla 56)', () => {
  it('mientras carga avisa con un estado ocupado', () => {
    mostrar(undefined, undefined, { [OBTENER]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true')
  })

  it('muestra el expediente y los requisitos que se pueden observar, sin ninguno marcado si no vienen de la verificación', async () => {
    mostrar()

    expect(await screen.findByRole('heading', { level: 1, name: 'Observar el expediente' })).toBeInTheDocument()
    expect(screen.getByText('Expediente 2026-000007')).toBeInTheDocument()
    const requisitos = within(screen.getByRole('group', { name: 'Requisitos observados' }))
    expect(requisitos.getAllByRole('checkbox')).toHaveLength(2)
    expect(requisitos.getByRole('checkbox', { name: 'Solicitud firmada' })).not.toBeChecked()
    expect(requisitos.getByRole('checkbox', { name: RELACION })).not.toBeChecked()
  })

  it('los requisitos no conformes de la verificación llegan preseleccionados (FR-266)', async () => {
    mostrar('/institucion/expedientes/e1/observar?requisito=r1')

    expect(await screen.findByRole('checkbox', { name: 'Solicitud firmada' })).toBeChecked()
    expect(screen.getByRole('checkbox', { name: RELACION })).not.toBeChecked()
  })

  it('la relación con el estudiante llega preseleccionada igual que cualquier requisito', async () => {
    mostrar('/institucion/expedientes/e1/observar?requisito=relacion_estudiante&requisito=r1')

    expect(await screen.findByRole('checkbox', { name: RELACION })).toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'Solicitud firmada' })).toBeChecked()
  })

  it('una clave que no es de este expediente se ignora', async () => {
    mostrar('/institucion/expedientes/e1/observar?requisito=otra')

    expect(await screen.findByRole('checkbox', { name: 'Solicitud firmada' })).not.toBeChecked()
  })

  it('dice cuántos días hábiles tendrá el administrado, según la institución, y que el plazo de atención se suspende', async () => {
    mostrar(undefined, () => expedienteDeGestion({ plazoSubsanacionDias: 3 }))

    expect(
      await screen.findByText('El administrado tendrá 3 días hábiles para subsanar. El plazo de atención queda suspendido hasta que subsane.'),
    ).toBeInTheDocument()
  })

  it('con un solo día hábil lo dice en singular', async () => {
    mostrar(undefined, () => expedienteDeGestion({ plazoSubsanacionDias: 1 }))

    expect(await screen.findByText(/El administrado tendrá 1 día hábil para subsanar\./)).toBeInTheDocument()
  })

  it('el motivo admite como máximo 500 caracteres', async () => {
    mostrar()

    expect(await screen.findByLabelText('Motivo de la observación')).toHaveAttribute('maxlength', '500')
  })

  it('envía el motivo y los requisitos marcados con la versión que vio la persona', async () => {
    const usuario = userEvent.setup()
    const api = mostrar('/institucion/expedientes/e1/observar?requisito=r1')

    await usuario.type(await screen.findByLabelText('Motivo de la observación'), 'La solicitud no tiene firma.')
    await usuario.click(screen.getByRole('button', { name: 'Observar el expediente' }))

    expect(await api.cuerpoDe(OBSERVAR)).toEqual({ versionEsperada: 1, motivo: 'La solicitud no tiene firma.', requisitosObservados: ['r1'] })
  })

  it('se pueden marcar y desmarcar requisitos antes de enviar', async () => {
    const usuario = userEvent.setup()
    const api = mostrar('/institucion/expedientes/e1/observar?requisito=r1', () =>
      expedienteDeGestion({ requisitosAVerificar: [REQUISITO_SOLICITUD, REQUISITO_CARTA, REQUISITO_RELACION] }),
    )

    await usuario.click(await screen.findByRole('checkbox', { name: 'Solicitud firmada' }))
    await usuario.click(screen.getByRole('checkbox', { name: 'Carta poder simple' }))
    await usuario.type(screen.getByLabelText('Motivo de la observación'), 'Falta la carta poder firmada.')
    await usuario.click(screen.getByRole('button', { name: 'Observar el expediente' }))

    expect(await api.cuerpoDe(OBSERVAR)).toEqual({ versionEsperada: 1, motivo: 'Falta la carta poder firmada.', requisitosObservados: ['r2'] })
  })

  it('sin texto no envía nada y deja el foco en el campo con el mensaje (RNF-16)', async () => {
    const usuario = userEvent.setup()
    const api = mostrar('/institucion/expedientes/e1/observar?requisito=r1')

    await usuario.click(await screen.findByRole('button', { name: 'Observar el expediente' }))

    const campo = screen.getByLabelText('Motivo de la observación')
    expect(campo).toHaveFocus()
    expect(campo).toHaveAccessibleDescription('Escriba el motivo con al menos 3 letras.')
    expect(api.veces(OBSERVAR)).toBe(0)
  })

  it('sin ningún requisito marcado no envía nada y lleva el foco a la primera casilla', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.type(await screen.findByLabelText('Motivo de la observación'), 'La solicitud no tiene firma.')
    await usuario.click(screen.getByRole('button', { name: 'Observar el expediente' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Marque al menos un requisito observado.')
    expect(screen.getByRole('checkbox', { name: 'Solicitud firmada' })).toHaveFocus()
    expect(api.veces(OBSERVAR)).toBe(0)
  })

  it('mientras envía deshabilita el botón para que un doble clic no observe dos veces', async () => {
    const usuario = userEvent.setup()
    const api = mostrar('/institucion/expedientes/e1/observar?requisito=r1', undefined, { [OBSERVAR]: () => new Promise<Response>(() => undefined) })

    await usuario.type(await screen.findByLabelText('Motivo de la observación'), 'La solicitud no tiene firma.')
    await usuario.click(screen.getByRole('button', { name: 'Observar el expediente' }))

    expect(await screen.findByRole('button', { name: 'Observando…' })).toBeDisabled()
    expect(api.veces(OBSERVAR)).toBe(1)
  })

  it('si otra persona cambió el expediente muestra el mensaje con el foco y «Actualizar» vuelve a cargarlo', async () => {
    const usuario = userEvent.setup()
    const api = mostrar('/institucion/expedientes/e1/observar?requisito=r1', undefined, { [OBSERVAR]: () => problema(409, 'conflicto_de_estado') })

    await usuario.type(await screen.findByLabelText('Motivo de la observación'), 'La solicitud no tiene firma.')
    await usuario.click(screen.getByRole('button', { name: 'Observar el expediente' }))

    const alerta = await screen.findByRole('alert')
    expect(alerta).toHaveTextContent('Otra persona cambió este expediente mientras usted lo revisaba.')
    expect(alerta).toHaveFocus()
    await usuario.click(screen.getByRole('button', { name: 'Actualizar' }))
    await screen.findByLabelText('Motivo de la observación')
    expect(api.veces(OBTENER)).toBe(2)
  })

  it('un expediente que ya no está en revisión lo dice y no ofrece observar', async () => {
    mostrar(undefined, () => expedienteDeGestion({ estado: 'observado', version: 2, accionesPermitidas: [] }))

    expect(await screen.findByRole('heading', { name: 'Este expediente ya no está en revisión' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ver el expediente' })).toHaveAttribute('href', '/institucion/expedientes/e1')
    expect(screen.queryByRole('button', { name: 'Observar el expediente' })).not.toBeInTheDocument()
  })

  it('el expediente propio queda bloqueado', async () => {
    mostrar(undefined, undefined, { [OBTENER]: () => problema(403, 'expediente_propio') })

    expect(await screen.findByRole('heading', { level: 1, name: 'No puede gestionar este expediente' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Observar el expediente' })).not.toBeInTheDocument()
  })

  it('un expediente inexistente se informa sin detalles', async () => {
    mostrar(undefined, undefined, { [OBTENER]: () => problema(404, 'no_encontrado') })

    expect(await screen.findByRole('heading', { name: 'No encontramos este expediente' })).toBeInTheDocument()
  })

  it('si falla la carga ofrece reintentar', async () => {
    mostrar(undefined, undefined, { [OBTENER]: () => problema(500, 'desconocido') })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Reintentar|Intentar de nuevo/ })).toBeInTheDocument()
  })
})
