/*
 * Contexto de institución (T070, FR-004, FR-005, RNF-14). Lee la identidad pública de la institución del subdominio con
 * `GET /institucion/actual` (la institución la determina el servidor; la interfaz nunca envía su identificador) y aplica
 * su color como acento institucional en la variable CSS `--color-institucion`.
 */
import { useQuery } from '@tanstack/react-query'
import { createContext, useContext, useEffect, type ReactNode } from 'react'
import { clienteDeApi, resolver } from '../../api/cliente'
import { ErrorDeApi } from '../../api/errores'
import type { components } from '../../api/esquema'

export type InstitucionPublica = components['schemas']['InstitucionPublica']

/** Estado de la carga de la institución. */
export type EstadoDeLaInstitucion =
  | { estado: 'cargando' }
  | { estado: 'lista'; institucion: InstitucionPublica }
  | { estado: 'error'; error: ErrorDeApi; reintentar: () => void }

/** Variable CSS del acento institucional (definida en tokens.css). */
export const VARIABLE_DEL_ACENTO = '--color-institucion'

const FORMATO_DE_COLOR = /^#[0-9A-Fa-f]{6}$/

/** Aplica el color institucional como acento; ignora un valor que no sea `#RRGGBB` para no inyectar CSS arbitrario. */
export function aplicarAcentoInstitucional(color: string, raiz: HTMLElement = document.documentElement): void {
  if (FORMATO_DE_COLOR.test(color)) {
    raiz.style.setProperty(VARIABLE_DEL_ACENTO, color)
  }
}

const Contexto = createContext<EstadoDeLaInstitucion | null>(null)

export const CLAVE_DE_LA_INSTITUCION = ['institucion', 'actual'] as const

export interface PropiedadesDelProveedor {
  /** Cliente de la API; por defecto el compartido de la aplicación. */
  cliente?: typeof clienteDeApi
  children: ReactNode
}

/** Carga la institución del subdominio, aplica su acento y la ofrece a los componentes hijos. */
export function ProveedorDeInstitucion({ cliente = clienteDeApi, children }: PropiedadesDelProveedor) {
  const consulta = useQuery({
    queryKey: CLAVE_DE_LA_INSTITUCION,
    queryFn: () => resolver(cliente.GET('/institucion/actual')),
    // La identidad de la institución casi no cambia; el servidor invalida con su propia caché (R-10).
    staleTime: 5 * 60_000,
  })

  const color = consulta.data?.colorInstitucional
  useEffect(() => {
    if (color !== undefined) {
      aplicarAcentoInstitucional(color)
    }
  }, [color])

  let valor: EstadoDeLaInstitucion
  if (consulta.data !== undefined) {
    valor = { estado: 'lista', institucion: consulta.data }
  } else if (consulta.error !== null) {
    valor = {
      estado: 'error',
      error: consulta.error instanceof ErrorDeApi ? consulta.error : new ErrorDeApi(0, 'sin_conexion'),
      reintentar: () => void consulta.refetch(),
    }
  } else {
    valor = { estado: 'cargando' }
  }

  return <Contexto value={valor}>{children}</Contexto>
}

/**
 * Si el despliegue activa los avisos por SMS (T379, FR-287). Es falso fuera del proveedor, mientras la institución carga, si no carga
 * o si la respuesta no trae el dato, de modo que un texto nunca promete un SMS que no se envía.
 */
export function useAvisosPorSms(): boolean {
  const valor = useContext(Contexto)
  return valor?.estado === 'lista' && valor.institucion.avisosPorSms === true
}

/** Logotipo de la institución (T380, FR-288), o `undefined` si no tiene, si aún carga o fuera del proveedor. */
export function useLogotipoDeLaInstitucion(): { logotipoUrl: string; nombre: string } | undefined {
  const valor = useContext(Contexto)
  if (valor?.estado !== 'lista' || !valor.institucion.logotipoUrl) {
    return undefined
  }
  return { logotipoUrl: valor.institucion.logotipoUrl, nombre: valor.institucion.nombre }
}

/** Estado de la institución actual; solo dentro de `ProveedorDeInstitucion`. */
export function useInstitucion(): EstadoDeLaInstitucion {
  const valor = useContext(Contexto)
  if (valor === null) {
    throw new Error('useInstitucion debe usarse dentro de ProveedorDeInstitucion.')
  }
  return valor
}
