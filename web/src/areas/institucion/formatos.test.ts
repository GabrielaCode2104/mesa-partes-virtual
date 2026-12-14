import { describe, expect, it } from 'vitest'
import { resumenDeHorario } from './formatos'

describe('resumenDeHorario', () => {
  const lunesAViernes = [1, 2, 3, 4, 5].map((diaSemana) => ({ diaSemana, horaApertura: '07:30', horaCierre: '13:30' }))

  const conRefrigerio = [1, 2, 3, 4, 5].flatMap((diaSemana) => [
    { diaSemana, horaApertura: '08:00', horaCierre: '13:00' },
    { diaSemana, horaApertura: '14:00', horaCierre: '17:00' },
  ])

  // T480 (enmienda 31, RNF-29 b): las horas se escriben con «a. m.» o «p. m.», como en el resto de la web.
  it('agrupa los días seguidos con el mismo horario', () => {
    expect(resumenDeHorario(lunesAViernes)).toEqual(['Lunes a viernes: 7:30 a. m. a 1:30 p. m.'])
  })

  it('agrupa lunes a viernes con refrigerio y une los tramos con «y» (T171, escenario 17)', () => {
    expect(resumenDeHorario(conRefrigerio)).toEqual(['Lunes a viernes: 8:00 a. m. a 1:00 p. m. y 2:00 p. m. a 5:00 p. m.'])
  })

  it('separa los días con otro horario y nombra los días sueltos', () => {
    const tramos = [...lunesAViernes, { diaSemana: 6, horaApertura: '08:00', horaCierre: '12:00' }]
    expect(resumenDeHorario(tramos)).toEqual(['Lunes a viernes: 7:30 a. m. a 1:30 p. m.', 'Sábado: 8:00 a. m. a 12:00 p. m.'])
  })

  it('un día con dos tramos los une en una misma línea', () => {
    const tramos = [
      { diaSemana: 1, horaApertura: '08:00', horaCierre: '12:00' },
      { diaSemana: 1, horaApertura: '14:00', horaCierre: '17:00' },
    ]
    expect(resumenDeHorario(tramos)).toEqual(['Lunes: 8:00 a. m. a 12:00 p. m. y 2:00 p. m. a 5:00 p. m.'])
  })

  it('un día con tres tramos los une con comas y una «y» final', () => {
    const tramos = [
      { diaSemana: 2, horaApertura: '08:00', horaCierre: '10:00' },
      { diaSemana: 2, horaApertura: '11:00', horaCierre: '13:00' },
      { diaSemana: 2, horaApertura: '15:00', horaCierre: '17:00' },
    ]
    expect(resumenDeHorario(tramos)).toEqual(['Martes: 8:00 a. m. a 10:00 a. m., 11:00 a. m. a 1:00 p. m. y 3:00 p. m. a 5:00 p. m.'])
  })

  it('no agrupa días que no son seguidos aunque tengan el mismo horario', () => {
    const tramos = [1, 3].map((diaSemana) => ({ diaSemana, horaApertura: '08:00', horaCierre: '12:00' }))
    expect(resumenDeHorario(tramos)).toEqual(['Lunes: 8:00 a. m. a 12:00 p. m.', 'Miércoles: 8:00 a. m. a 12:00 p. m.'])
  })

  it('no agrupa días seguidos con distinto número de tramos', () => {
    const tramos = [
      { diaSemana: 1, horaApertura: '08:00', horaCierre: '13:00' },
      { diaSemana: 1, horaApertura: '14:00', horaCierre: '17:00' },
      { diaSemana: 2, horaApertura: '08:00', horaCierre: '13:00' },
    ]
    expect(resumenDeHorario(tramos)).toEqual([
      'Lunes: 8:00 a. m. a 1:00 p. m. y 2:00 p. m. a 5:00 p. m.',
      'Martes: 8:00 a. m. a 1:00 p. m.',
    ])
  })

  it('sin tramos no hay líneas', () => {
    expect(resumenDeHorario([])).toEqual([])
  })
})
