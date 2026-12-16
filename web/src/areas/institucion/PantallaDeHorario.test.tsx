import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { problema, renderizar, simularApi } from '../../pruebas/ayudas'
import { PantallaDeHorario } from './PantallaDeHorario'

const OBTENER = 'GET /admin/horario'
const GUARDAR = 'PUT /admin/horario'

const LUNES_A_VIERNES = [1, 2, 3, 4, 5].map((diaSemana) => ({ diaSemana, horaApertura: '07:30', horaCierre: '13:30' }))
/** Lunes a viernes con refrigerio: mañana y tarde (T170). */
const CON_REFRIGERIO = [1, 2, 3, 4, 5].flatMap((diaSemana) => [
  { diaSemana, horaApertura: '08:00', horaCierre: '13:00' },
  { diaSemana, horaApertura: '14:00', horaCierre: '17:00' },
])

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}, tramos = LUNES_A_VIERNES) {
  const api = simularApi({
    [OBTENER]: () => Response.json({ tramos }),
    [GUARDAR]: () => Response.json({ tramos }),
    ...respuestas,
  })
  renderizar(<PantallaDeHorario cliente={api.cliente} />, { ruta: '/institucion/horario' })
  return api
}

const TODOS_LOS_DIAS = [1, 2, 3, 4, 5, 6, 7].map((diaSemana) => ({ diaSemana, horaApertura: '07:30', horaCierre: '13:30' }))

/** Guarda confirmando la advertencia de los días sin marcar (T509), que aparece cuando falta marcar algún día. */
async function guardarConfirmando(usuario: ReturnType<typeof userEvent.setup>) {
  await usuario.click(await screen.findByRole('button', { name: 'Guardar horario' }))
  await usuario.click(await screen.findByRole('button', { name: 'Guardar de todos modos' }))
}

/** T509 (enmienda 32, FR-322, FR-264): guardar con días sin marcar advierte antes de enviar. */
describe('PantallaDeHorario: advertencia de los días sin marcar (T509)', () => {
  it('con días sin marcar advierte, nombra los días y no envía nada hasta confirmar', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await usuario.click(await screen.findByRole('button', { name: 'Guardar horario' }))

    expect(await screen.findByText('Los días sin marcar quedarán sin atención')).toBeInTheDocument()
    expect(screen.getByText(/sábado y domingo/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Guardar de todos modos' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Revisar el horario' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Guardar horario' })).not.toBeInTheDocument()
    expect(api.veces(GUARDAR)).toBe(0)
  })

  it('«Guardar de todos modos» guarda el horario', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()

    await guardarConfirmando(usuario)

    await waitFor(() => expect(api.veces(GUARDAR)).toBe(1))
    expect(await screen.findByText(/Horario guardado/)).toBeInTheDocument()
    expect(screen.queryByText('Los días sin marcar quedarán sin atención')).not.toBeInTheDocument()
  })

  it('«Revisar el horario» vuelve al formulario sin guardar y conserva lo marcado', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await usuario.click(await screen.findByRole('button', { name: 'Guardar horario' }))

    await usuario.click(await screen.findByRole('button', { name: 'Revisar el horario' }))

    expect(screen.getByRole('button', { name: 'Guardar horario' })).toBeInTheDocument()
    expect(screen.queryByText('Los días sin marcar quedarán sin atención')).not.toBeInTheDocument()
    expect(screen.getByRole('checkbox', { name: 'Atiende el lunes' })).toBeChecked()
    expect(api.veces(GUARDAR)).toBe(0)
  })

  it('con todos los días marcados no advierte y guarda directo', async () => {
    const usuario = userEvent.setup()
    const api = mostrar({}, TODOS_LOS_DIAS)

    await usuario.click(await screen.findByRole('button', { name: 'Guardar horario' }))

    await waitFor(() => expect(api.veces(GUARDAR)).toBe(1))
    expect(screen.queryByText('Los días sin marcar quedarán sin atención')).not.toBeInTheDocument()
  })

  it('si el horario tiene un error, muestra el error y no la advertencia', async () => {
    const usuario = userEvent.setup()
    mostrar()
    await screen.findByLabelText('Cierre del primer tramo del miércoles')
    fireEvent.change(screen.getByLabelText('Cierre del primer tramo del miércoles'), { target: { value: '07:00' } })

    await usuario.click(screen.getByRole('button', { name: 'Guardar horario' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('el cierre debe ser posterior a la apertura')
    expect(screen.queryByText('Los días sin marcar quedarán sin atención')).not.toBeInTheDocument()
  })
})

/** Pantalla 26 (T126, T170, FR-030): horario de atención por día, con uno o varios tramos de apertura y cierre. */
describe('PantallaDeHorario', () => {
  it('muestra los siete días: los de atención marcados y los demás con sus horas deshabilitadas', async () => {
    mostrar()

    expect(await screen.findByRole('checkbox', { name: 'Atiende el lunes' })).toBeChecked()
    expect(screen.getByLabelText('Apertura del primer tramo del lunes')).toHaveValue('07:30')
    expect(screen.getByLabelText('Cierre del primer tramo del viernes')).toHaveValue('13:30')
    expect(screen.getByRole('checkbox', { name: 'Atiende el sábado' })).not.toBeChecked()
    expect(screen.getByLabelText('Apertura del primer tramo del sábado')).toBeDisabled()
    expect(screen.getByLabelText('Cierre del primer tramo del domingo')).toBeDisabled()
  })

  it('marcar un día habilita sus horas', async () => {
    const usuario = userEvent.setup()
    mostrar()

    await usuario.click(await screen.findByRole('checkbox', { name: 'Atiende el sábado' }))

    expect(screen.getByLabelText('Apertura del primer tramo del sábado')).toBeEnabled()
  })

  it('guarda solo los días marcados con sus horas y lo confirma con el aviso de la auditoría', async () => {
    const usuario = userEvent.setup()
    const api = mostrar()
    await usuario.click(await screen.findByRole('checkbox', { name: 'Atiende el sábado' }))
    fireEvent.change(screen.getByLabelText('Cierre del primer tramo del sábado'), { target: { value: '12:00' } })
    await usuario.click(screen.getByRole('checkbox', { name: 'Atiende el viernes' }))

    await guardarConfirmando(usuario)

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
    await screen.findByLabelText('Cierre del primer tramo del miércoles')
    fireEvent.change(screen.getByLabelText('Cierre del primer tramo del miércoles'), { target: { value: '07:00' } })

    await usuario.click(screen.getByRole('button', { name: 'Guardar horario' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'El horario no es válido. El miércoles el cierre debe ser posterior a la apertura. No se guardó ningún cambio.',
    )
    expect(screen.getByLabelText('Apertura del primer tramo del miércoles')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByLabelText('Cierre del primer tramo del miércoles')).toHaveAttribute('aria-invalid', 'true')
    expect(api.veces(GUARDAR)).toBe(0)
  })

  it('si la API rechaza el horario muestra su mensaje', async () => {
    const usuario = userEvent.setup()
    mostrar({ [GUARDAR]: () => problema(422, 'horario_invalido') })
    await usuario.click(await screen.findByRole('checkbox', { name: 'Atiende el sábado' }))

    await guardarConfirmando(usuario)

    expect(await screen.findByRole('alert')).toHaveTextContent('El horario no es válido. Revise que los tramos no se solapen')
    // Regla única al guardar (RNF-27 b, enmienda 7): pantalla de configuración sin lista; con el error conserva lo marcado.
    expect(screen.getByRole('checkbox', { name: 'Atiende el sábado' })).toBeChecked()
  })

  /** T223 (FR-264, RNF-16): vaciar el horario con trámites activos lista los trámites y lleva a desactivarlos. */
  describe('con trámites activos (FR-264)', () => {
    const CONFLICTO = () =>
      new Response(
        JSON.stringify({
          type: 'about:blank',
          title: 'x',
          status: 409,
          codigo: 'horario_con_tramites_activos',
          totalTramitesActivos: 22,
          tramitesActivos: [
            { id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b61', nombre: 'Constancia de estudios' },
            { id: '0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b62', nombre: 'Traslado' },
          ],
        }),
        { status: 409, headers: { 'Content-Type': 'application/problem+json' } },
      )

    it('el 409 explica qué hacer, lista los trámites activos y dice cuántos más hay', async () => {
      const usuario = userEvent.setup()
      mostrar({ [GUARDAR]: CONFLICTO }, [{ diaSemana: 1, horaApertura: '08:00', horaCierre: '13:00' }]) // al desmarcar el lunes queda vacío

      await usuario.click(await screen.findByRole('checkbox', { name: 'Atiende el lunes' }))
      await guardarConfirmando(usuario)

      const aviso = await screen.findByRole('alert')
      expect(aviso).toHaveTextContent('No se puede dejar a la institución sin horario de atención mientras tenga trámites activos')
      expect(aviso).toHaveTextContent('Desactive esos trámites')
      expect(within(aviso).getAllByRole('listitem').map((i) => i.textContent)).toEqual(['Constancia de estudios', 'Traslado'])
      expect(aviso).toHaveTextContent('y 20 más')
    })

    it('el aviso del 409 enlaza a Trámites para desactivarlos', async () => {
      const usuario = userEvent.setup()
      mostrar({ [GUARDAR]: CONFLICTO }, [{ diaSemana: 1, horaApertura: '08:00', horaCierre: '13:00' }]) // al desmarcar el lunes queda vacío

      await usuario.click(await screen.findByRole('checkbox', { name: 'Atiende el lunes' }))
      await guardarConfirmando(usuario)

      expect(await screen.findByRole('link', { name: 'Ir a Trámites para desactivarlos' })).toHaveAttribute('href', '/institucion/tramites')
    })
  })

  it('Descartar cambios devuelve el horario guardado', async () => {
    const usuario = userEvent.setup()
    mostrar()
    await usuario.click(await screen.findByRole('checkbox', { name: 'Atiende el lunes' }))
    expect(screen.getByLabelText('Apertura del primer tramo del lunes')).toBeDisabled()

    await usuario.click(screen.getByRole('button', { name: 'Descartar cambios' }))

    expect(screen.getByRole('checkbox', { name: 'Atiende el lunes' })).toBeChecked()
    expect(screen.getByLabelText('Apertura del primer tramo del lunes')).toBeEnabled()
  })

  it('si no carga, explica qué pasó y permite reintentar', async () => {
    mostrar({ [OBTENER]: () => problema(500, 'error') })

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reintentar' })).toBeInTheDocument()
  })

  describe('varios tramos por día (T170, escenario 17)', () => {
    it('carga los dos tramos de cada día con sus horas', async () => {
      mostrar({}, CON_REFRIGERIO)

      expect(await screen.findByLabelText('Cierre del primer tramo del lunes')).toHaveValue('13:00')
      expect(screen.getByLabelText('Apertura del segundo tramo del lunes')).toHaveValue('14:00')
      expect(screen.getByLabelText('Cierre del segundo tramo del viernes')).toHaveValue('17:00')
    })

    it('guarda todos los tramos de cada día', async () => {
      const usuario = userEvent.setup()
      const api = mostrar({}, CON_REFRIGERIO)

      await guardarConfirmando(usuario)

      await waitFor(() => expect(api.veces(GUARDAR)).toBe(1))
      expect(await api.cuerpoDe(GUARDAR)).toEqual({ tramos: CON_REFRIGERIO })
    })

    it('«Agregar tramo» suma un tramo de tarde al día y se envía con la mañana', async () => {
      const usuario = userEvent.setup()
      const api = mostrar()

      await usuario.click(await screen.findByRole('button', { name: 'Agregar tramo al lunes' }))
      expect(screen.getByLabelText('Apertura del segundo tramo del lunes')).toHaveValue('14:00')
      fireEvent.change(screen.getByLabelText('Cierre del primer tramo del lunes'), { target: { value: '13:00' } })
      fireEvent.change(screen.getByLabelText('Cierre del segundo tramo del lunes'), { target: { value: '17:00' } })
      await guardarConfirmando(usuario)

      await waitFor(() => expect(api.veces(GUARDAR)).toBe(1))
      const cuerpo = (await api.cuerpoDe(GUARDAR)) as { tramos: { diaSemana: number; horaApertura: string; horaCierre: string }[] }
      expect(cuerpo.tramos.filter((tramo) => tramo.diaSemana === 1)).toEqual([
        { diaSemana: 1, horaApertura: '07:30', horaCierre: '13:00' },
        { diaSemana: 1, horaApertura: '14:00', horaCierre: '17:00' },
      ])
    })

    it('«Quitar tramo» quita ese tramo; con un solo tramo no se puede quitar', async () => {
      const usuario = userEvent.setup()
      const api = mostrar({}, CON_REFRIGERIO)
      expect(await screen.findByRole('button', { name: 'Quitar tramo, primer tramo del lunes' })).toBeEnabled()

      await usuario.click(screen.getByRole('button', { name: 'Quitar tramo, segundo tramo del lunes' }))

      expect(screen.queryByLabelText('Apertura del segundo tramo del lunes')).toBeNull()
      expect(screen.getByRole('button', { name: 'Quitar tramo, primer tramo del lunes' })).toBeDisabled()
      await guardarConfirmando(usuario)
      await waitFor(() => expect(api.veces(GUARDAR)).toBe(1))
      const cuerpo = (await api.cuerpoDe(GUARDAR)) as { tramos: { diaSemana: number }[] }
      expect(cuerpo.tramos.filter((tramo) => tramo.diaSemana === 1)).toHaveLength(1)
      expect(cuerpo.tramos.filter((tramo) => tramo.diaSemana === 2)).toHaveLength(2)
    })

    it('no se agregan tramos a un día que no se atiende', async () => {
      mostrar()

      expect(await screen.findByRole('button', { name: 'Agregar tramo al sábado' })).toBeDisabled()
    })

    it('«Agregar tramo» se habilita al marcar el día y se deshabilita al desmarcarlo (enmienda 6)', async () => {
      const usuario = userEvent.setup()
      mostrar()
      const agregar = await screen.findByRole('button', { name: 'Agregar tramo al sábado' })
      const atiende = screen.getByRole('checkbox', { name: 'Atiende el sábado' })

      await usuario.click(atiende)
      expect(agregar).toBeEnabled()
      await usuario.click(agregar)
      expect(screen.getByLabelText('Apertura del segundo tramo del sábado')).toBeEnabled()

      await usuario.click(atiende)
      expect(agregar).toBeDisabled()
    })

    it('dos tramos que se cruzan no se envían: lo dice con el día y marca los dos tramos', async () => {
      const usuario = userEvent.setup()
      const api = mostrar({}, CON_REFRIGERIO)
      await screen.findByLabelText('Apertura del segundo tramo del miércoles')
      fireEvent.change(screen.getByLabelText('Apertura del segundo tramo del miércoles'), { target: { value: '12:30' } })

      await usuario.click(screen.getByRole('button', { name: 'Guardar horario' }))

      expect(await screen.findByRole('alert')).toHaveTextContent(
        'El horario no es válido. Dos tramos del miércoles se cruzan. El segundo debe empezar cuando el primero termina o después. No se guardó ningún cambio.',
      )
      expect(screen.getByLabelText('Cierre del primer tramo del miércoles')).toHaveAttribute('aria-invalid', 'true')
      expect(screen.getByLabelText('Apertura del segundo tramo del miércoles')).toHaveAttribute('aria-invalid', 'true')
      expect(screen.getByLabelText('Apertura del primer tramo del miércoles')).not.toHaveAttribute('aria-invalid', 'true')
      expect(api.veces(GUARDAR)).toBe(0)
    })

    it('un cierre anterior a la apertura en el segundo tramo dice cuál es el tramo', async () => {
      const usuario = userEvent.setup()
      const api = mostrar({}, CON_REFRIGERIO)
      await screen.findByLabelText('Cierre del segundo tramo del miércoles')
      fireEvent.change(screen.getByLabelText('Cierre del segundo tramo del miércoles'), { target: { value: '13:30' } })

      await usuario.click(screen.getByRole('button', { name: 'Guardar horario' }))

      expect(await screen.findByRole('alert')).toHaveTextContent(
        'El horario no es válido. El miércoles, en el segundo tramo, el cierre debe ser posterior a la apertura. No se guardó ningún cambio.',
      )
      expect(screen.getByLabelText('Cierre del segundo tramo del miércoles')).toHaveAttribute('aria-invalid', 'true')
      expect(screen.getByLabelText('Cierre del primer tramo del miércoles')).not.toHaveAttribute('aria-invalid', 'true')
      expect(api.veces(GUARDAR)).toBe(0)
    })

    it('un tramo que empieza justo cuando termina el anterior es válido', async () => {
      const usuario = userEvent.setup()
      const api = mostrar({}, CON_REFRIGERIO)
      await screen.findByLabelText('Apertura del segundo tramo del lunes')
      fireEvent.change(screen.getByLabelText('Apertura del segundo tramo del lunes'), { target: { value: '13:00' } })

      await guardarConfirmando(usuario)

      await waitFor(() => expect(api.veces(GUARDAR)).toBe(1))
    })

    it('«Copiar este horario a los demás días marcados» copia los tramos a los días marcados y no a los demás', async () => {
      const usuario = userEvent.setup()
      const api = mostrar({}, [
        { diaSemana: 1, horaApertura: '08:00', horaCierre: '13:00' },
        { diaSemana: 1, horaApertura: '14:00', horaCierre: '17:00' },
        { diaSemana: 2, horaApertura: '09:00', horaCierre: '10:00' },
        { diaSemana: 3, horaApertura: '09:00', horaCierre: '10:00' },
      ])
      await usuario.click(await screen.findByRole('button', { name: 'Copiar este horario a los demás días marcados, desde el lunes' }))

      expect(await screen.findByRole('status')).toHaveTextContent(
        'Se copió el horario del lunes a los demás días marcados. Revíselo y pulse «Guardar horario» para conservarlo.',
      )
      expect(screen.getByLabelText('Apertura del segundo tramo del martes')).toHaveValue('14:00')
      expect(screen.getByLabelText('Cierre del primer tramo del miércoles')).toHaveValue('13:00')
      expect(screen.queryByLabelText('Apertura del segundo tramo del jueves')).toBeNull()
      await guardarConfirmando(usuario)
      await waitFor(() => expect(api.veces(GUARDAR)).toBe(1))
      expect(await api.cuerpoDe(GUARDAR)).toEqual({
        tramos: [1, 2, 3].flatMap((diaSemana) => [
          { diaSemana, horaApertura: '08:00', horaCierre: '13:00' },
          { diaSemana, horaApertura: '14:00', horaCierre: '17:00' },
        ]),
      })
    })

    it('copiar sin otros días marcados avisa qué hacer y no cambia nada', async () => {
      const usuario = userEvent.setup()
      mostrar({}, [{ diaSemana: 1, horaApertura: '08:00', horaCierre: '13:00' }])

      await usuario.click(await screen.findByRole('button', { name: 'Copiar este horario a los demás días marcados, desde el lunes' }))

      expect(await screen.findByRole('status')).toHaveTextContent('No hay otros días marcados')
    })

    it('el botón de copiar solo se ofrece en los días que se atienden', async () => {
      mostrar()

      await screen.findByRole('button', { name: 'Copiar este horario a los demás días marcados, desde el lunes' })
      expect(screen.queryByRole('button', { name: 'Copiar este horario a los demás días marcados, desde el sábado' })).toBeNull()
      expect(within(screen.getByRole('table')).getAllByRole('button', { name: /^Copiar este horario/ })).toHaveLength(5)
    })
  })
})
