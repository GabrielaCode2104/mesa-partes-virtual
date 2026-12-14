/*
 * Ajuste automático del logotipo en el navegador (T467, enmienda 28 del módulo 2, R-230, FR-006 del módulo 1).
 * Cualquier PNG, JPEG o WebP se encaja centrado en un lienzo cuadrado de 512 × 512 px con el fondo pergamino, sin recortar ni
 * deformar, y se reexporta como PNG (o como WebP si el PNG pasa de 1 MB). Al dibujar de nuevo la imagen se pierden los
 * metadatos (EXIF, ubicación). El servidor repite su validación estricta como segunda barrera.
 *
 * La geometría (`calcularEncaje`) es pura; el dibujo y la exportación pasan por un `EntornoDeAjuste` para poder probarlos sin
 * lienzo real, porque jsdom no implementa `canvas`.
 */
import { LOGOTIPO_BYTES_MAXIMOS } from '../../../reglasDelServidor'
import { COLOR_DE_FONDO } from './contraste'

/** Lado del lienzo cuadrado, en píxeles. */
export const LADO_DEL_LOGOTIPO = 512

/** Tamaño máximo del archivo que acepta el servidor (`Logotipo.TamanoMaximo`, T476). */
export const MAXIMO_DE_BYTES_DEL_AJUSTE = LOGOTIPO_BYTES_MAXIMOS

/** Calidades de WebP que se prueban, de mayor a menor, hasta que el archivo cabe en 1 MB. */
const CALIDADES_DE_WEBP = [0.92, 0.8, 0.6, 0.4, 0.2] as const

export type TipoDeLogotipoAjustado = 'image/png' | 'image/webp'

/** La imagen no se pudo ajustar; el mensaje está listo para mostrarse a la persona. */
export class ErrorDeAjusteDeLogotipo extends Error {
  constructor(mensaje: string) {
    super(mensaje)
    this.name = 'ErrorDeAjusteDeLogotipo'
  }
}

export const MENSAJE_ILEGIBLE ='No pudimos leer la imagen. Elija un archivo PNG, JPEG o WebP en buen estado.'
const MENSAJE_PESADA = 'La imagen sigue siendo demasiado pesada después del ajuste. Elija una imagen más sencilla.'

export interface ImagenDecodificada {
  ancho: number
  alto: number
  origen: CanvasImageSource
  /** Libera la memoria de la imagen decodificada. */
  liberar: () => void
}

export interface LienzoDeAjuste {
  rellenar: (color: string, x: number, y: number, ancho: number, alto: number) => void
  dibujar: (imagen: ImagenDecodificada, x: number, y: number, ancho: number, alto: number) => void
  exportar: (tipo: TipoDeLogotipoAjustado, calidad?: number) => Promise<Blob | null>
}

export interface EntornoDeAjuste {
  decodificar: (archivo: Blob) => Promise<ImagenDecodificada>
  crearLienzo: (lado: number) => LienzoDeAjuste
}

export interface Encaje {
  ancho: number
  alto: number
  x: number
  y: number
}

/**
 * Medidas y posición con las que una imagen de `ancho` × `alto` cabe centrada en el lienzo: se reduce con la misma proporción
 * hasta que quepa, no se amplía si ya es más pequeña y ninguna medida llega a cero.
 */
export function calcularEncaje(ancho: number, alto: number): Encaje {
  if (!Number.isFinite(ancho) || !Number.isFinite(alto) || ancho <= 0 || alto <= 0) {
    throw new ErrorDeAjusteDeLogotipo(MENSAJE_ILEGIBLE)
  }
  const factor = Math.min(LADO_DEL_LOGOTIPO / ancho, LADO_DEL_LOGOTIPO / alto, 1)
  const anchoFinal = Math.max(1, Math.round(ancho * factor))
  const altoFinal = Math.max(1, Math.round(alto * factor))
  return {
    ancho: anchoFinal,
    alto: altoFinal,
    x: Math.round((LADO_DEL_LOGOTIPO - anchoFinal) / 2),
    y: Math.round((LADO_DEL_LOGOTIPO - altoFinal) / 2),
  }
}

export interface LogotipoAjustado {
  archivo: File
  tipo: TipoDeLogotipoAjustado
  ancho: number
  alto: number
}

/** Ajusta la imagen elegida; el archivo devuelto no conserva el nombre ni los metadatos del original. */
export async function ajustarLogotipo(archivo: Blob, entorno: EntornoDeAjuste = entornoDelNavegador()): Promise<LogotipoAjustado> {
  let imagen: ImagenDecodificada
  try {
    imagen = await entorno.decodificar(archivo)
  } catch {
    throw new ErrorDeAjusteDeLogotipo(MENSAJE_ILEGIBLE)
  }

  try {
    const encaje = calcularEncaje(imagen.ancho, imagen.alto)
    const lienzo = entorno.crearLienzo(LADO_DEL_LOGOTIPO)
    lienzo.rellenar(COLOR_DE_FONDO, 0, 0, LADO_DEL_LOGOTIPO, LADO_DEL_LOGOTIPO)
    lienzo.dibujar(imagen, encaje.x, encaje.y, encaje.ancho, encaje.alto)

    const png = await exportarOError(lienzo, 'image/png')
    if (png.size <= MAXIMO_DE_BYTES_DEL_AJUSTE) {
      return resultado(png, 'image/png', 'logotipo.png')
    }

    for (const calidad of CALIDADES_DE_WEBP) {
      const webp = await exportarOError(lienzo, 'image/webp', calidad)
      if (webp.type === 'image/webp' && webp.size <= MAXIMO_DE_BYTES_DEL_AJUSTE) {
        return resultado(webp, 'image/webp', 'logotipo.webp')
      }
    }
    throw new ErrorDeAjusteDeLogotipo(MENSAJE_PESADA)
  } finally {
    imagen.liberar()
  }
}

async function exportarOError(lienzo: LienzoDeAjuste, tipo: TipoDeLogotipoAjustado, calidad?: number): Promise<Blob> {
  const blob = await lienzo.exportar(tipo, calidad)
  if (blob === null) {
    throw new ErrorDeAjusteDeLogotipo(MENSAJE_ILEGIBLE)
  }
  return blob
}

function resultado(blob: Blob, tipo: TipoDeLogotipoAjustado, nombre: string): LogotipoAjustado {
  return {
    archivo: new File([blob], nombre, { type: tipo }),
    tipo,
    ancho: LADO_DEL_LOGOTIPO,
    alto: LADO_DEL_LOGOTIPO,
  }
}

/** Entorno real: `createImageBitmap` (o un `<img>` si no existe) y un `<canvas>` en memoria. */
export function entornoDelNavegador(): EntornoDeAjuste {
  return {
    decodificar: decodificarEnElNavegador,
    crearLienzo: (lado) => {
      const lienzo = document.createElement('canvas')
      lienzo.width = lado
      lienzo.height = lado
      const contexto = lienzo.getContext('2d')
      if (contexto === null) {
        throw new ErrorDeAjusteDeLogotipo(MENSAJE_ILEGIBLE)
      }
      contexto.imageSmoothingEnabled = true
      contexto.imageSmoothingQuality = 'high'
      return {
        rellenar: (color, x, y, ancho, alto) => {
          contexto.fillStyle = color
          contexto.fillRect(x, y, ancho, alto)
        },
        dibujar: (imagen, x, y, ancho, alto) => contexto.drawImage(imagen.origen, x, y, ancho, alto),
        exportar: (tipo, calidad) => new Promise((resolver) => lienzo.toBlob(resolver, tipo, calidad)),
      }
    },
  }
}

async function decodificarEnElNavegador(archivo: Blob): Promise<ImagenDecodificada> {
  if (typeof createImageBitmap === 'function') {
    // `from-image` respeta la orientación EXIF de las fotos antes de que los metadatos se descarten.
    const mapa = await createImageBitmap(archivo, { imageOrientation: 'from-image' })
    return { ancho: mapa.width, alto: mapa.height, origen: mapa, liberar: () => mapa.close() }
  }
  const direccion = URL.createObjectURL(archivo)
  try {
    const elemento = new Image()
    elemento.src = direccion
    await elemento.decode()
    return {
      ancho: elemento.naturalWidth,
      alto: elemento.naturalHeight,
      origen: elemento,
      liberar: () => URL.revokeObjectURL(direccion),
    }
  } catch (error) {
    URL.revokeObjectURL(direccion)
    throw error
  }
}
