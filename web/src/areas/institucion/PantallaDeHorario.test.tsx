import { fireEvent, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../pruebas/ayudas'
import { PantallaDeHorario } from './PantallaDeHorario'

const OBTENER = 'GET /admin/horario'
const GUARDAR = 'PUT /admin/horario'

const LUNES_A_VIERNES = [1, 2, 3, 4, 5].map((diaSemana) => ({ diaSemana, horaApertura: '07:30', horaCierre: '13:30' }))

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}, tramos = LUNES_A_VIERNES) {
  const api = simularApi({
    [OBTENER]: () => Response.json({ tramos }),
    [GUARDAR]: () => Response.json({ tramos }),
    ...respuestas,
  })
  renderizar(<PantallaDeHorario cliente={api.cliente} />, { ruta: '/institucion/horario' })
  return api
}

/** Pantalla 26 (T126, FR-030): horario de atención por día, con apertura y cierre. */
describe('PantallaDeHorario', () => {
  it('muestra los siete días: los de atención marcados y los demás con sus horas deshabilitadas', async () => {
    mostrar()

    expect(await screen.findByRole('checkbox', { name: 'Atiende el lunes' })).toBeChecked()
    expect(screen.getByLabelText('Apertura del lunes')).toHaveValue('07:30')
    expect(screen.getByLabelText('Cierre del viernes')).toHaveValue('13:30')
    expect(screen.getByRole('checkbox', { name: 'Atiende el sábado' })).not.toBeChecked()
    expect(screen.getByLabelText('Apertura del sábado')).toBeDisabled()
    expect(screen.getByLabelText('Cierre del domingo')).toBeDisabled()
  })

  it('marcar un día habilita sus horas', async () => {
    const usuario = userEvent.setup()
    mostrar()

    await usuario.click(await screen.findByRole('checkbox', { name: 'Atiende el sábado' }))

    expect(screen.getByLabelText('Apertura del sábado')).toBeEnabled()
  })

  it('guarda solo los días marcados con sus horas y lo confirma con el aviso de la auditoría', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await usuario.click(await screen.findByRole('checkbox', { name: 'Atiende el sábado' }))
    fireEvent.change(screen.getByLabelText('Cierre del sábado'), { target: { value: '12:00' } })
    await usuario.click(screen.getByRole('checkbox', { name: 'Atiende el viernes' }))

    await usuario.click(screen.getByRole('button', { name: 'Guardar horario' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Horario guardado. Los cambios quedan registrados en la auditoría.')
    expect(await api.cuerpoDe(GUARDAR)).toEqual({
      tramos: [
        { diaSemana: 1, horaApertura: '07:30', horaCierre: '13:30' },
        { diaSemana: 2, horaApertura: '07:30', horaCierre: '13:30' },
        { diaSemana: 3, horaApertura: '07:30', horaCierre: '13:30' },
        { diaSemana: 4, horaApertura: '07:30', horaCierre: '13:30' },
        { diaSemana: 6, horaApertura: '07:30', horaCierre: '12:00' },
      ],
    })
  })

  it('un cierre que no es posterior a la apertura no se envía y señala el día', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await screen.findByLabelText('Cierre del miércoles')
    fireEvent.change(screen.getByLabelText('Cierre del miércoles'), { target: { value: '07:00' } })

    await usuario.click(screen.getByRole('button', { name: 'Guardar horario' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'El horario no es válido: el miércoles el cierre debe ser posterior a la apertura. No se guardó ningún cambio.',
    )
    expect(screen.getByLabelText('Apertura del miércoles')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByLabelText('Cierre del miércoles')).toHaveAttribute('aria-invalid', 'true')
    expect(api.veces(GUARDAR)).toBe(0)
  })

  it('si la API rechaza el horario muestra su mensaje', async () => {
    const usuario = userEvent.setup()
    mostrar({ [GUARDAR]: () => problema(422, 'horario_invalido') })

    await usuario.click(await screen.findByRole('button', { name: 'Guardar horario' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('El horario no es válido. Revise que los tramos no se solapen')
  })

  it('conserva los tramos adicionales de un día al guardar', async () => {
    const usuario = userEvent.setup()
    const tramos = [
      { diaSemana: 1, horaApertura: '08:00', horaCierre: '12:00' },
      { diaSemana: 1, horaApertura: '14:00', horaCierre: '17:00' },
    ]
    const api = mostrar({}, tramos)

    await usuario.click(await screen.findByRole('button', { name: 'Guardar horario' }))

    await waitFor(() => expect(api.veces(GUARDAR)).toBe(1))
    expect(await api.cuerpoDe(GUARDAR)).toEqual({ tramos })
  })

  it('Descartar cambios devuelve el horario guardado', async () => {
    const usuario = userEvent.setup()
    mostrar()
    await usuario.click(await screen.findByRole('checkbox', { name: 'Atiende el lunes' }))
    expect(screen.getByLabelText('Apertura del lunes')).toBeDisabled()

    await usuario.click(screen.getByRole('button', { name: 'Descartar cambios' }))

    expect(screen.getByRole('checkbox', { name: 'Atiende el lunes' })).toBeChecked()
    expect(screen.getByLabelText('Apertura del lunes')).toBeEnabled()
  })

  it('si no carga, explica qué pasó y permite reintentar', async () => {
    mostrar({ [OBTENER]: () => problema(500, 'error') })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reintentar' })).toBeInTheDocument()
  })
})
