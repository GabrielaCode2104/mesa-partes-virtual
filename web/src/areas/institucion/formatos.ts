/*
 * Formatos del panel de administración (T126): fechas en español sin depender de la zona horaria del navegador y resumen del
 * horario de atención (pantalla 7). Las fechas de un día inhábil llegan como `AAAA-MM-DD`: se leen por partes y no con `Date`,
 * que las movería de día según la zona horaria.
 */
import type { components } from '../../api/esquema'

type Tramo = components['schemas']['Horario']['tramos'][number]

const MESES = [
  'enero',
  'febrero',
  'marzo',
  'abril',
  'mayo',
  'junio',
  'julio',
  'agosto',
  'septiembre',
  'octubre',
  'noviembre',
  'diciembre',
]

/** Días de la semana según el contrato: 1 es lunes y 7 es domingo. */
export const DIAS_DE_LA_SEMANA = ['lunes', 'martes', 'miércoles', 'jueves', 'viernes', 'sábado', 'domingo'] as const

function partes(fecha: string): { anio: number; mes: number; dia: number } {
  const [anio = 0, mes = 1, dia = 1] = fecha.slice(0, 10).split('-').map(Number)
  return { anio, mes, dia }
}

/** «8 de diciembre». */
export function fechaCorta(fecha: string): string {
  const { mes, dia } = partes(fecha)
  return `${dia} de ${MESES[mes - 1] ?? ''}`
}

/** «8 de diciembre de 2026». */
export function fechaLarga(fecha: string): string {
  return `${fechaCorta(fecha)} de ${partes(fecha).anio}`
}

/** La fecha de hoy como `AAAA-MM-DD`, en la zona horaria de quien mira la pantalla. */
export function hoyLocal(): string {
  const ahora = new Date()
  const dos = (numero: number) => String(numero).padStart(2, '0')
  return `${ahora.getFullYear()}-${dos(ahora.getMonth() + 1)}-${dos(ahora.getDate())}`
}

/** «26/11/2026 09:42», en la hora local de quien mira la pantalla. */
export function fechaYHora(instante: string): string {
  const fecha = new Date(instante)
  const dos = (numero: number) => String(numero).padStart(2, '0')
  return `${dos(fecha.getDate())}/${dos(fecha.getMonth() + 1)}/${fecha.getFullYear()} ${dos(fecha.getHours())}:${dos(fecha.getMinutes())}`
}

/** `07:30` o `07:30:00` se muestran como `7:30`. */
function hora(texto: string): string {
  const [horas = '0', minutos = '00'] = texto.split(':')
  return `${Number(horas)}:${minutos.slice(0, 2)}`
}

function mayuscula(texto: string): string {
  return `${texto.charAt(0).toUpperCase()}${texto.slice(1)}`
}

/** Une los tramos de un día: «a», «a y b» o «a, b y c». */
function unirTramos(tramos: readonly string[]): string {
  const ultimo = tramos[tramos.length - 1] ?? ''
  return tramos.length <= 1 ? ultimo : `${tramos.slice(0, -1).join(', ')} y ${ultimo}`
}

/**
 * Líneas del resumen del horario (T171): los días seguidos con el mismo horario se agrupan («Lunes a viernes: 8:00 a 13:00 y
 * 14:00 a 17:00»); los tramos de un día se unen con «y». Los días sin atención no aparecen.
 */
export function resumenDeHorario(tramos: readonly Tramo[]): string[] {
  const tramosPorDia = new Map<number, string[]>()
  for (const tramo of [...tramos].sort((a, b) => a.diaSemana - b.diaSemana || a.horaApertura.localeCompare(b.horaApertura))) {
    const delDia = tramosPorDia.get(tramo.diaSemana) ?? []
    delDia.push(`${hora(tramo.horaApertura)} a ${hora(tramo.horaCierre)}`)
    tramosPorDia.set(tramo.diaSemana, delDia)
  }
  const porDia = new Map([...tramosPorDia].map(([dia, delDia]) => [dia, unirTramos(delDia)] as const))

  const lineas: string[] = []
  const dias = [...porDia.keys()].sort((a, b) => a - b)
  let inicio = 0
  while (inicio < dias.length) {
    const primero = dias[inicio] ?? 0
    const texto = porDia.get(primero) ?? ''
    let fin = inicio
    while (dias[fin + 1] === (dias[fin] ?? 0) + 1 && porDia.get(dias[fin + 1] ?? 0) === texto) {
      fin += 1
    }
    const ultimo = dias[fin] ?? primero
    const nombre = (dia: number) => DIAS_DE_LA_SEMANA[dia - 1] ?? ''
    const rotulo = fin === inicio ? mayuscula(nombre(primero)) : `${mayuscula(nombre(primero))} a ${nombre(ultimo)}`
    lineas.push(`${rotulo}: ${texto}`)
    inicio = fin + 1
  }
  return lineas
}
