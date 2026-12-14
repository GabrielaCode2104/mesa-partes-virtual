/*
 * Elección del logotipo con ajuste automático y vista previa (T468, enmienda 28 del módulo 2, R-230). Lo usan el registro y la
 * edición de una institución: al elegir un archivo se comprueba su tipo, el navegador lo ajusta (`ajusteDeLogotipo.ts`) y la
 * vista previa muestra exactamente la versión que se sube. Mientras se ajusta no hay archivo, y `ajustando` lo avisa para que la
 * pantalla no deje guardar sin el logotipo.
 */
import { useCallback, useEffect, useRef, useState } from 'react'
import { ErrorDeAjusteDeLogotipo, MENSAJE_ILEGIBLE, ajustarLogotipo } from './ajusteDeLogotipo'
import { errorDelLogotipo } from './logotipo'

export interface LogotipoElegido {
  /** Archivo ya ajustado, listo para subir; nulo si no se eligió ninguno, si falló o mientras se ajusta. */
  archivo: File | null
  /** Dirección de la vista previa del archivo ajustado. */
  vista: string | null
  /** Mensaje de error de la elección, o `undefined`. */
  error: string | undefined
  ajustando: boolean
  elegir: (elegido: File | null) => void
}

export function useLogotipoElegido(): LogotipoElegido {
  const [archivo, setArchivo] = useState<File | null>(null)
  const [vista, setVista] = useState<string | null>(null)
  const [error, setError] = useState<string | undefined>()
  const [ajustando, setAjustando] = useState(false)
  // Cada elección tiene su turno: si se elige otro archivo mientras uno se ajusta, el resultado viejo se descarta.
  const turno = useRef(0)

  useEffect(() => {
    if (archivo === null || typeof URL.createObjectURL !== 'function') {
      setVista(null)
      return undefined
    }
    const direccion = URL.createObjectURL(archivo)
    setVista(direccion)
    return () => URL.revokeObjectURL(direccion)
  }, [archivo])

  const elegir = useCallback((elegido: File | null) => {
    turno.current += 1
    const propio = turno.current
    setArchivo(null)
    if (elegido === null) {
      setError(undefined)
      setAjustando(false)
      return
    }
    const errorDeTipo = errorDelLogotipo(elegido)
    if (errorDeTipo !== undefined) {
      setError(errorDeTipo)
      setAjustando(false)
      return
    }
    setError(undefined)
    setAjustando(true)
    ajustarLogotipo(elegido).then(
      (ajustado) => {
        if (propio === turno.current) {
          setArchivo(ajustado.archivo)
          setAjustando(false)
        }
      },
      (falla: unknown) => {
        if (propio === turno.current) {
          setError(falla instanceof ErrorDeAjusteDeLogotipo ? falla.message : MENSAJE_ILEGIBLE)
          setAjustando(false)
        }
      },
    )
  }, [])

  return { archivo, vista, error, ajustando, elegir }
}
