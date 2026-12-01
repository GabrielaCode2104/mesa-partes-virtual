import { describe, expect, it } from 'vitest'
import { fechaCorta, fechaLarga, fechaYHora, resumenDeHorario } from './formatos'

describe('fechaCorta y fechaLarga', () => {
  it('escriben la fecha en español sin depender de la zona horaria', () => {
    expect(fechaCorta('2026-12-08')).toBe('8 de diciembre')
    expect(fechaLarga('2027-01-01')).toBe('1 de enero de 2027')
  })
})

describe('fechaYHora', () => {
  it('muestra día, mes, año y hora con dos dígitos', () => {
    expect(fechaYHora('2026-11-26T09:42:00-05:00')).toMatch(/^\d{2}\/\d{2}\/2026 \d{2}:\d{2}$/)
  })
})

describe('resumenDeHorario', () => {
  const lunesAViernes = [1, 2, 3, 4, 5].map((diaSemana) => ({ diaSemana, horaApertura: '07:30', horaCierre: '13:30' }))

  const conRefrigerio = [1, 2, 3, 4, 5].flatMap((diaSemana) => [
    { diaSemana, horaApertura: '08:00', horaCierre: '13:00' },
    { diaSemana, horaApertura: '14:00', horaCierre: '17:00' },
  ])

  it('agrupa los días seguidos con el mismo horario', () => {
    expect(resumenDeHorario(lunesAViernes)).toEqual(['Lunes a viernes: 7:30 a 13:30'])
  })

  it('agrupa lunes a viernes con refrigerio y une los tramos con «y» (T171, escenario 17)', () => {
    expect(resumenDeHorario(conRefrigerio)).toEqual(['Lunes a viernes: 8:00 a 13:00 y 14:00 a 17:00'])
  })

  it('separa los días con otro horario y nombra los días sueltos', () => {
    const tramos = [...lunesAViernes, { diaSemana: 6, horaApertura: '08:00', horaCierre: '12:00' }]
    expect(resumenDeHorario(tramos)).toEqual(['Lunes a viernes: 7:30 a 13:30', 'Sábado: 8:00 a 12:00'])
  })

  it('un día con dos tramos los une en una misma línea', () => {
    const tramos = [
      { diaSemana: 1, horaApertura: '08:00', horaCierre: '12:00' },
      { diaSemana: 1, horaApertura: '14:00', horaCierre: '17:00' },
    ]
    expect(resumenDeHorario(tramos)).toEqual(['Lunes: 8:00 a 12:00 y 14:00 a 17:00'])
  })

  it('un día con tres tramos los une con comas y una «y» final', () => {
    const tramos = [
      { diaSemana: 2, horaApertura: '08:00', horaCierre: '10:00' },
      { diaSemana: 2, horaApertura: '11:00', horaCierre: '13:00' },
      { diaSemana: 2, horaApertura: '15:00', horaCierre: '17:00' },
    ]
    expect(resumenDeHorario(tramos)).toEqual(['Martes: 8:00 a 10:00, 11:00 a 13:00 y 15:00 a 17:00'])
  })

  it('no agrupa días que no son seguidos aunque tengan el mismo horario', () => {
    const tramos = [1, 3].map((diaSemana) => ({ diaSemana, horaApertura: '08:00', horaCierre: '12:00' }))
    expect(resumenDeHorario(tramos)).toEqual(['Lunes: 8:00 a 12:00', 'Miércoles: 8:00 a 12:00'])
  })

  it('no agrupa días seguidos con distinto número de tramos', () => {
    const tramos = [
      { diaSemana: 1, horaApertura: '08:00', horaCierre: '13:00' },
      { diaSemana: 1, horaApertura: '14:00', horaCierre: '17:00' },
      { diaSemana: 2, horaApertura: '08:00', horaCierre: '13:00' },
    ]
    expect(resumenDeHorario(tramos)).toEqual(['Lunes: 8:00 a 13:00 y 14:00 a 17:00', 'Martes: 8:00 a 13:00'])
  })

  it('sin tramos no hay líneas', () => {
    expect(resumenDeHorario([])).toEqual([])
  })
})
