import { describe, expect, it } from 'vitest'
import {
  ErrorDeAjusteDeLogotipo,
  LADO_DEL_LOGOTIPO,
  ajustarLogotipo,
  calcularEncaje,
  type EntornoDeAjuste,
  type ImagenDecodificada,
} from './ajusteDeLogotipo'
import { COLOR_DE_FONDO } from './contraste'

const UN_MB = 1_048_576

describe('calcularEncaje (la imagen cabe centrada en el lienzo de 512 × 512, sin recortar ni deformar)', () => {
  it('una imagen vertical queda con bandas a los lados', () => {
    expect(calcularEncaje(800, 1200)).toEqual({ ancho: 341, alto: 512, x: 86, y: 0 })
  })

  it('una imagen horizontal queda con bandas arriba y abajo', () => {
    expect(calcularEncaje(1200, 800)).toEqual({ ancho: 512, alto: 341, x: 0, y: 86 })
  })

  it('una imagen de más de 1024 px se reduce hasta caber', () => {
    expect(calcularEncaje(3000, 2000)).toEqual({ ancho: 512, alto: 341, x: 0, y: 86 })
    expect(calcularEncaje(2048, 2048)).toEqual({ ancho: 512, alto: 512, x: 0, y: 0 })
  })

  it('una imagen cuadrada del tamaño del lienzo lo llena', () => {
    expect(calcularEncaje(512, 512)).toEqual({ ancho: 512, alto: 512, x: 0, y: 0 })
  })

  it('una imagen más pequeña que el lienzo no se amplía y queda centrada', () => {
    expect(calcularEncaje(100, 60)).toEqual({ ancho: 100, alto: 60, x: 206, y: 226 })
  })

  it('nunca produce una medida de cero, ni siquiera con una imagen de un píxel de ancho', () => {
    const encaje = calcularEncaje(1, 4000)

    expect(encaje.ancho).toBe(1)
    expect(encaje.alto).toBe(LADO_DEL_LOGOTIPO)
  })

  it.each([
    [800, 1200],
    [1200, 800],
    [3000, 2000],
    [333, 777],
  ])('conserva la proporción de %i × %i con un error menor de un píxel', (ancho, alto) => {
    const encaje = calcularEncaje(ancho, alto)

    expect(Math.abs(encaje.ancho / encaje.alto - ancho / alto) * encaje.alto).toBeLessThan(1)
    expect(encaje.x + encaje.ancho).toBeLessThanOrEqual(LADO_DEL_LOGOTIPO)
    expect(encaje.y + encaje.alto).toBeLessThanOrEqual(LADO_DEL_LOGOTIPO)
  })

  it.each([
    [0, 100],
    [100, 0],
    [-5, 100],
    [Number.NaN, 100],
  ])('rechaza las medidas no válidas %s × %s', (ancho, alto) => {
    expect(() => calcularEncaje(ancho, alto)).toThrow(ErrorDeAjusteDeLogotipo)
  })
})

interface Llamada {
  accion: 'rellenar' | 'dibujar' | 'exportar'
  datos: unknown[]
}

/** Entorno falso: jsdom no implementa `canvas` ni `createImageBitmap`. */
function entornoFalso(
  imagen: { ancho: number; alto: number } | Error,
  tamanosDeLaExportacion: number[] = [50_000],
) {
  const llamadas: Llamada[] = []
  let lado: number | undefined
  let liberada = 0
  let exportaciones = 0
  const entorno: EntornoDeAjuste = {
    decodificar: async () => {
      if (imagen instanceof Error) {
        throw imagen
      }
      const decodificada: ImagenDecodificada = {
        ancho: imagen.ancho,
        alto: imagen.alto,
        origen: {} as CanvasImageSource,
        liberar: () => {
          liberada += 1
        },
      }
      return decodificada
    },
    crearLienzo: (ladoPedido) => {
      lado = ladoPedido
      return {
        rellenar: (...datos) => llamadas.push({ accion: 'rellenar', datos }),
        dibujar: (_imagen, ...datos) => llamadas.push({ accion: 'dibujar', datos }),
        exportar: async (tipo, calidad) => {
          llamadas.push({ accion: 'exportar', datos: [tipo, calidad] })
          const tamano = tamanosDeLaExportacion[Math.min(exportaciones, tamanosDeLaExportacion.length - 1)] ?? 0
          exportaciones += 1
          return new Blob([new Uint8Array(tamano)], { type: tipo })
        },
      }
    },
  }
  return { entorno, llamadas, lado: () => lado, liberada: () => liberada }
}

const archivoDeEntrada = () => new File([new Uint8Array(10)], 'mi-foto-personal.jpg', { type: 'image/jpeg' })

describe('ajustarLogotipo', () => {
  it('dibuja el fondo pergamino en un lienzo de 512 × 512 y exporta un PNG', async () => {
    const { entorno, llamadas, lado } = entornoFalso({ ancho: 512, alto: 512 })

    const ajustado = await ajustarLogotipo(archivoDeEntrada(), entorno)

    expect(lado()).toBe(512)
    expect(llamadas[0]).toEqual({ accion: 'rellenar', datos: [COLOR_DE_FONDO, 0, 0, 512, 512] })
    expect(COLOR_DE_FONDO).toBe('#f3ebdd')
    expect(ajustado.tipo).toBe('image/png')
    expect(ajustado.archivo.type).toBe('image/png')
    expect(ajustado.archivo.name).toBe('logotipo.png')
    expect(ajustado.ancho).toBe(512)
    expect(ajustado.alto).toBe(512)
  })

  it('no conserva el nombre del archivo original, que puede contener datos personales', async () => {
    const { entorno } = entornoFalso({ ancho: 300, alto: 300 })

    const ajustado = await ajustarLogotipo(archivoDeEntrada(), entorno)

    expect(ajustado.archivo.name).not.toContain('foto')
  })

  it('una imagen vertical se dibuja centrada, sin deformarla', async () => {
    const { entorno, llamadas } = entornoFalso({ ancho: 800, alto: 1200 })

    await ajustarLogotipo(archivoDeEntrada(), entorno)

    expect(llamadas.find((l) => l.accion === 'dibujar')?.datos).toEqual([86, 0, 341, 512])
  })

  it('una imagen horizontal se dibuja centrada, sin deformarla', async () => {
    const { entorno, llamadas } = entornoFalso({ ancho: 1200, alto: 800 })

    await ajustarLogotipo(archivoDeEntrada(), entorno)

    expect(llamadas.find((l) => l.accion === 'dibujar')?.datos).toEqual([0, 86, 512, 341])
  })

  it('una imagen de más de 1024 px se reduce y el archivo resultante cabe en el límite del servidor', async () => {
    const { entorno, llamadas } = entornoFalso({ ancho: 4000, alto: 3000 })

    const ajustado = await ajustarLogotipo(archivoDeEntrada(), entorno)

    expect(llamadas.find((l) => l.accion === 'dibujar')?.datos).toEqual([0, 64, 512, 384])
    expect(ajustado.ancho).toBeLessThanOrEqual(1024)
    expect(ajustado.alto).toBeLessThanOrEqual(1024)
    expect(ajustado.archivo.size).toBeLessThanOrEqual(UN_MB)
  })

  it('si el PNG pasa de 1 MB, lo exporta como WebP', async () => {
    const { entorno, llamadas } = entornoFalso({ ancho: 512, alto: 512 }, [UN_MB + 1, 200_000])

    const ajustado = await ajustarLogotipo(archivoDeEntrada(), entorno)

    const exportaciones = llamadas.filter((l) => l.accion === 'exportar').map((l) => l.datos[0])
    expect(exportaciones).toEqual(['image/png', 'image/webp'])
    expect(ajustado.tipo).toBe('image/webp')
    expect(ajustado.archivo.name).toBe('logotipo.webp')
    expect(ajustado.archivo.size).toBe(200_000)
  })

  it('si el WebP todavía pasa de 1 MB, baja la calidad hasta que cabe', async () => {
    const { entorno, llamadas } = entornoFalso({ ancho: 512, alto: 512 }, [UN_MB + 1, UN_MB + 1, UN_MB + 1, 300_000])

    const ajustado = await ajustarLogotipo(archivoDeEntrada(), entorno)

    const calidades = llamadas.filter((l) => l.datos[0] === 'image/webp').map((l) => l.datos[1] as number)
    expect(calidades.length).toBeGreaterThanOrEqual(3)
    expect([...calidades].sort((a, b) => b - a)).toEqual(calidades)
    expect(new Set(calidades).size).toBe(calidades.length)
    expect(ajustado.archivo.size).toBe(300_000)
  })

  it('si ninguna calidad cabe en 1 MB, informa el error y no devuelve archivo', async () => {
    const { entorno } = entornoFalso({ ancho: 512, alto: 512 }, [UN_MB + 1])

    await expect(ajustarLogotipo(archivoDeEntrada(), entorno)).rejects.toBeInstanceOf(ErrorDeAjusteDeLogotipo)
  })

  it('una imagen que el navegador no puede leer da un error claro y no crea el lienzo', async () => {
    const { entorno, lado } = entornoFalso(new Error('decodificación fallida'))

    const error = await ajustarLogotipo(archivoDeEntrada(), entorno).catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ErrorDeAjusteDeLogotipo)
    expect((error as Error).message).toBe('No pudimos leer la imagen. Elija un archivo PNG, JPEG o WebP en buen estado.')
    expect(lado()).toBeUndefined()
  })

  it('si el navegador no entrega el archivo exportado, da un error claro', async () => {
    const { entorno } = entornoFalso({ ancho: 100, alto: 100 })
    const sinArchivo: EntornoDeAjuste = {
      ...entorno,
      crearLienzo: (lado) => ({ ...entorno.crearLienzo(lado), exportar: async () => null }),
    }

    await expect(ajustarLogotipo(archivoDeEntrada(), sinArchivo)).rejects.toBeInstanceOf(ErrorDeAjusteDeLogotipo)
  })

  it('libera la imagen decodificada al terminar, bien o mal', async () => {
    const bien = entornoFalso({ ancho: 100, alto: 100 })
    await ajustarLogotipo(archivoDeEntrada(), bien.entorno)
    const mal = entornoFalso({ ancho: 512, alto: 512 }, [UN_MB + 1])
    await ajustarLogotipo(archivoDeEntrada(), mal.entorno).catch(() => undefined)

    expect(bien.liberada()).toBe(1)
    expect(mal.liberada()).toBe(1)
  })

  it('los mensajes de error están en usted y no llevan dos puntos a mitad de frase', async () => {
    const ilegible = await ajustarLogotipo(archivoDeEntrada(), entornoFalso(new Error('x')).entorno).catch((e: unknown) => e as Error)
    const pesado = await ajustarLogotipo(archivoDeEntrada(), entornoFalso({ ancho: 9, alto: 9 }, [UN_MB + 1]).entorno).catch(
      (e: unknown) => e as Error,
    )

    for (const error of [ilegible, pesado]) {
      expect((error as Error).message).not.toContain(':')
    }
  })
})
