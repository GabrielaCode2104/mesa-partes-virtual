/*
 * Formato de fechas y horas de toda la web (T373, RNF-29 b). Las fechas se escriben `dd/mm/aaaa` (03/12/2026) y las horas van sin
 * cero inicial y con «a. m.» o «p. m.» (3:27 p. m.), siempre en la hora de Lima (R-18). Ninguna pantalla tiene un formato propio.
 */

const ZONA = 'America/Lima'

/** Partes de un instante en la hora de Lima, con la hora en reloj de 24 horas. */
const PARTES = new Intl.DateTimeFormat('es-PE', {
  timeZone: ZONA,
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
  hour: 'numeric',
  minute: '2-digit',
  hourCycle: 'h23',
})

function partesDeLima(instante: string | Date): { dia: string; mes: string; anio: string; hora: number; minutos: string } {
  const partes = PARTES.formatToParts(typeof instante === 'string' ? new Date(instante) : instante)
  const valor = (tipo: Intl.DateTimeFormatPartTypes) => partes.find((parte) => parte.type === tipo)?.value ?? ''
  return { dia: valor('day'), mes: valor('month'), anio: valor('year'), hora: Number(valor('hour')), minutos: valor('minute') }
}

/** «03/12/2026», la fecha de un instante en la hora de Lima. */
export function fechaDeLima(instante: string | Date): string {
  const { dia, mes, anio } = partesDeLima(instante)
  return `${dia}/${mes}/${anio}`
}

/** «3:27 p. m.», una hora de pared en reloj de 24 horas, con espacios normales. */
function aReloj12(hora: number, minutos: string): string {
  const enDoce = hora % 12 === 0 ? 12 : hora % 12
  return `${enDoce}:${minutos} ${hora < 12 ? 'a. m.' : 'p. m.'}`
}

/** «3:27 p. m.», la hora de un instante en la hora de Lima, con espacios normales. */
export function horaDeLima(instante: string | Date): string {
  const { hora, minutos } = partesDeLima(instante)
  return aReloj12(hora, minutos)
}

/**
 * «7:30 a. m.», una hora del día que llega como `HH:mm` o `HH:mm:ss` (la apertura o el cierre del horario de atención). Es una hora
 * de pared de la institución, no un instante, así que no se convierte de zona.
 */
export function horaDelDia(texto: string): string {
  const [horas = '0', minutos = '00'] = texto.split(':')
  return aReloj12(Number(horas), minutos.slice(0, 2))
}

/**
 * Cierra una oración con un solo punto (T505, RNF-29): «a. m.» y «p. m.» ya terminan en punto, así que una frase que acaba en
 * una hora no lleva otro. Úselo en toda frase cuyo último dato sea una hora.
 */
export function finDeOracion(texto: string): string {
  return `${texto.replace(/\.+$/, '')}.`
}

/** «03/12/2026 a las 3:27 p. m.», en la hora de Lima. */
export function fechaYHoraDeLima(instante: string | Date): string {
  return `${fechaDeLima(instante)} a las ${horaDeLima(instante)}`
}

/**
 * «25/12/2026», para un día que llega como `AAAA-MM-DD` (un día inhábil). Se lee por partes y no con `Date`, que lo movería de día
 * según la zona horaria. Si el texto trae hora, se ignora.
 */
export function fechaDelDia(dia: string): string {
  const [anio = '', mes = '', numero = ''] = dia.slice(0, 10).split('-')
  return `${numero}/${mes}/${anio}`
}
