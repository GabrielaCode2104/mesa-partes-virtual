/*
 * Detector de mención del DNI del editor de trámites (T233, FR-271, Decreto Legislativo 1246). Es la misma regla que el detector
 * del dominio (`DetectorDeMencionDeDni`): reconoce «DNI», «D.N.I.» y «documento nacional de identidad» como palabras completas,
 * sin distinguir mayúsculas ni tildes. Solo sirve para advertir mientras se escribe: el servidor devuelve la advertencia definitiva
 * al guardar y el trámite se guarda igual.
 */

const SIGLA = /(?<![\p{L}\p{N}])d\.?n\.?i\.?(?![\p{L}\p{N}])/u
const DOCUMENTO_NACIONAL = /documento\s+nacional\s+de\s+identidad/

function sinTildes(texto: string): string {
  return texto.normalize('NFD').replace(/\p{Mn}/gu, '').normalize('NFC')
}

/** Indica si el texto menciona el DNI; un texto vacío o indefinido no lo menciona. */
export function mencionaElDni(texto: string | undefined): boolean {
  if (texto === undefined || texto.trim() === '') {
    return false
  }
  const normalizado = sinTildes(texto).toLowerCase()
  return SIGLA.test(normalizado) || DOCUMENTO_NACIONAL.test(normalizado)
}
