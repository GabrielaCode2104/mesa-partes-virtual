import { readdirSync, readFileSync } from 'node:fs'
import { join, relative, resolve, sep } from 'node:path'
import { describe, expect, it } from 'vitest'
import { fechaDeLima, fechaDelDia, fechaYHoraDeLima, finDeOracion, horaDeLima, horaDelDia } from './formatoDeFechas'

describe('horaDelDia (T480)', () => {
  it.each([
    ['07:30', '7:30 a. m.'],
    ['07:30:00', '7:30 a. m.'],
    ['13:30', '1:30 p. m.'],
    ['17:00', '5:00 p. m.'],
    ['12:00', '12:00 p. m.'],
    ['00:05', '12:05 a. m.'],
    ['23:59', '11:59 p. m.'],
  ])('la hora %s se escribe %s', (texto, esperado) => {
    expect(horaDelDia(texto)).toBe(esperado)
    expect(horaDelDia(texto)).not.toMatch(/[  ]/)
  })
})

/*
 * RNF-29 b (T373, observación 11): las fechas se escriben `dd/mm/aaaa`, las horas van sin cero inicial y con «a. m.» o «p. m.», y
 * siempre en la hora de Lima. Un solo módulo da ese formato y las pantallas no tienen formatos propios.
 */

describe('fechaDeLima', () => {
  it('escribe dd/mm/aaaa con el día y el mes de dos cifras', () => {
    expect(fechaDeLima('2026-12-03T20:27:00Z')).toBe('03/12/2026')
    expect(fechaDeLima('2026-11-30T15:00:00Z')).toBe('30/11/2026')
    expect(fechaDeLima('2027-01-09T15:00:00Z')).toBe('09/01/2027')
  })

  it('usa la fecha de Lima y no la del instante universal', () => {
    // 04/12/2026 03:30 UTC son las 10:30 p. m. del 03/12/2026 en Lima.
    expect(fechaDeLima('2026-12-04T03:30:00Z')).toBe('03/12/2026')
    expect(fechaDeLima('2026-12-04T05:00:00Z')).toBe('04/12/2026')
  })

  it('acepta un objeto Date', () => {
    expect(fechaDeLima(new Date('2026-12-03T20:27:00Z'))).toBe('03/12/2026')
  })
})

describe('horaDeLima', () => {
  it.each([
    ['2026-12-03T20:27:00Z', '3:27 p. m.'],
    ['2026-12-03T14:30:00Z', '9:30 a. m.'],
    ['2026-12-03T05:05:00Z', '12:05 a. m.'],
    ['2026-12-03T17:00:00Z', '12:00 p. m.'],
    ['2026-12-03T15:09:00Z', '10:09 a. m.'],
  ])('%s se escribe %s, sin cero inicial en la hora y con espacios normales', (instante, esperado) => {
    expect(horaDeLima(instante)).toBe(esperado)
    expect(horaDeLima(instante)).not.toMatch(/[  ]/)
  })

  it('acepta un objeto Date', () => {
    expect(horaDeLima(new Date('2026-12-03T20:27:00Z'))).toBe('3:27 p. m.')
  })
})

describe('fechaYHoraDeLima', () => {
  it('une la fecha y la hora con «a las»', () => {
    expect(fechaYHoraDeLima('2026-12-03T20:27:00Z')).toBe('03/12/2026 a las 3:27 p. m.')
    expect(fechaYHoraDeLima('2026-11-26T14:42:00Z')).toBe('26/11/2026 a las 9:42 a. m.')
  })

  it('cambia de día según la hora de Lima', () => {
    expect(fechaYHoraDeLima('2026-12-04T03:30:00Z')).toBe('03/12/2026 a las 10:30 p. m.')
  })
})

describe('fechaDelDia', () => {
  it('escribe un día AAAA-MM-DD sin moverlo por la zona horaria', () => {
    expect(fechaDelDia('2026-12-25')).toBe('25/12/2026')
    expect(fechaDelDia('2027-01-01')).toBe('01/01/2027')
    expect(fechaDelDia('2099-12-08')).toBe('08/12/2099')
  })

  it('ignora la hora si el texto la trae', () => {
    expect(fechaDelDia('2026-12-25T00:00:00')).toBe('25/12/2026')
  })
})

describe('finDeOracion (T505)', () => {
  it('no duplica el punto cuando el texto ya termina en «a. m.» o «p. m.»', () => {
    expect(finDeOracion('vence el 09/12/2026 a las 5:00 p. m.')).toBe('vence el 09/12/2026 a las 5:00 p. m.')
    expect(finDeOracion('surte efecto a las 8:00 a. m.')).toBe('surte efecto a las 8:00 a. m.')
  })

  it('agrega el punto cuando falta', () => {
    expect(finDeOracion('Pago aprobado el 03/12/2026')).toBe('Pago aprobado el 03/12/2026.')
    expect(finDeOracion('Listo')).toBe('Listo.')
  })

  it('deja un solo punto aunque el texto traiga dos', () => {
    expect(finDeOracion('a las 5:00 p. m..')).toBe('a las 5:00 p. m.')
  })
})

describe('un solo módulo de formato de fechas', () => {
  const RAIZ_DE_LA_SPA = resolve(process.cwd(), 'src')
  const MODULO = 'api/formatoDeFechas.ts'

  function archivosDeProduccion(carpeta: string): string[] {
    return readdirSync(carpeta, { withFileTypes: true }).flatMap((entrada) => {
      const ruta = join(carpeta, entrada.name)
      if (entrada.isDirectory()) return archivosDeProduccion(ruta)
      const esPrueba = /\.test\.(ts|tsx)$/.test(entrada.name)
      return /\.(ts|tsx)$/.test(entrada.name) && !entrada.name.endsWith('.d.ts') && !esPrueba ? [ruta] : []
    })
  }

  it('ningún otro archivo formatea fechas con Intl.DateTimeFormat ni con toLocale*String', () => {
    const infractores = archivosDeProduccion(RAIZ_DE_LA_SPA)
      .map((ruta) => ({ ruta: relative(RAIZ_DE_LA_SPA, ruta).split(sep).join('/'), codigo: readFileSync(ruta, 'utf8') }))
      .filter(({ ruta, codigo }) => ruta !== MODULO && /Intl\.DateTimeFormat|\.toLocale(Date|Time)?String/.test(codigo))
      .map(({ ruta }) => ruta)

    expect(infractores, `Use ${MODULO} en lugar de formatos propios.`).toEqual([])
  })
})
