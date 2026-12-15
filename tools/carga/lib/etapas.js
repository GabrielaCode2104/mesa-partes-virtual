/*
 * Etapas de la prueba de estrés (T519). Funciones puras: el script las usa para armar los escalones de k6 y para etiquetar cada
 * solicitud con la etapa en que se hizo, de modo que el resumen pueda decir en qué etapa se cruzó un umbral (el punto de quiebre).
 */

/** Fracción del máximo de usuarios virtuales que alcanza cada etapa. Son seis: empieza suave y termina en el máximo. */
const FRACCIONES = [0.1, 0.2, 0.35, 0.55, 0.75, 1]

/** Segundos que tarda en subir al número de usuarios de la etapa; el resto de la etapa se sostiene. */
const SEGUNDOS_DE_SUBIDA = 5

/**
 * Seis etapas crecientes, cada una con su ventana de tiempo `[desdeSegundos, hastaSegundos)`. Los usuarios nunca se repiten ni
 * bajan de uno, y la última etapa llega a `maximo` (con un mínimo de seis usuarios, para que las seis etapas sean distintas).
 */
export function construirEtapas({ maximo, segundosPorEtapa, prefijo }) {
  const tope = Math.max(maximo, FRACCIONES.length)
  const etapas = []
  let anterior = 0
  FRACCIONES.forEach((fraccion, indice) => {
    const usuarios = Math.max(Math.round(tope * fraccion), anterior + 1)
    anterior = usuarios
    etapas.push({
      id: `${prefijo}-${indice + 1}`,
      usuarios,
      desdeSegundos: indice * segundosPorEtapa,
      hastaSegundos: (indice + 1) * segundosPorEtapa,
    })
  })
  return etapas
}

/** El identificador de la etapa que corresponde al tiempo transcurrido; pasado el final se queda en la última. */
export function etapaEn(milisegundosTranscurridos, etapas) {
  const segundos = milisegundosTranscurridos / 1000
  return (etapas.find((etapa) => segundos >= etapa.desdeSegundos && segundos < etapa.hastaSegundos) ?? etapas.at(-1)).id
}

/** Los `stages` de un ejecutor `ramping-vus`: sube y sostiene cada etapa, y baja a cero al final. */
export function escalonesDeK6(etapas, segundosDeBajada) {
  const escalones = []
  for (const etapa of etapas) {
    const duracion = etapa.hastaSegundos - etapa.desdeSegundos
    escalones.push({ duration: `${SEGUNDOS_DE_SUBIDA}s`, target: etapa.usuarios })
    escalones.push({ duration: `${duracion - SEGUNDOS_DE_SUBIDA}s`, target: etapa.usuarios })
  }
  escalones.push({ duration: `${segundosDeBajada}s`, target: 0 })
  return escalones
}
