/*
 * Pantalla 12: institución no encontrada o no disponible (T085, FR-005). Distingue una dirección que no existe de una
 * institución desactivada y de un fallo de conexión: con un fallo de red no se afirma que la institución no exista.
 */
import { Boton, Filete } from '../../../componentes'
import { ErrorDeApi } from '../../../api/errores'

export interface PropiedadesDeInstitucionNoDisponible {
  error: ErrorDeApi
  /** Vuelve a pedir la institución; solo se ofrece ante un fallo de conexión o del servidor. */
  alReintentar?: () => void
}

type Variante = { sello: string; titulo: string; texto: string; extra?: string }

function varianteDe(error: ErrorDeApi): Variante {
  if (error.codigo === 'institucion_no_encontrada') {
    return {
      sello: 'NO REGISTRADA',
      titulo: 'No encontramos esta institución',
      texto: 'Revise que la dirección esté bien escrita. Si la institución le dio un enlace, use ese enlace exacto.',
    }
  }
  if (error.codigo === 'institucion_no_disponible') {
    return {
      sello: 'NO DISPONIBLE',
      titulo: 'Esta institución no está disponible por ahora',
      texto: 'La institución existe, pero su mesa de partes está desactivada.',
      extra: 'No podrá ingresar ni registrarse hasta que se reactive.',
    }
  }
  return { sello: '', titulo: 'No pudimos abrir esta institución', texto: error.message }
}

export function InstitucionNoDisponible({ error, alReintentar }: PropiedadesDeInstitucionNoDisponible) {
  const { sello, titulo, texto, extra } = varianteDe(error)

  return (
    <main className="mx-auto flex min-h-dvh w-full max-w-lg flex-col items-center justify-center gap-5 bg-pergamino p-8 text-center">
      {sello ? (
        <span
          className="sello sello-aviso size-28 flex-col text-center leading-snug tracking-widest"
          style={{ transform: 'rotate(-10deg)' }}
        >
          {sello}
        </span>
      ) : null}
      <h1 className="font-titulo text-2xl leading-snug">{titulo}</h1>
      <p className="text-base leading-relaxed text-tinta-suave">{texto}</p>
      <Filete className="w-full" />
      {extra ? <p className="text-sm leading-relaxed text-tinta-tenue">{extra}</p> : null}
      {alReintentar !== undefined && error.codigo !== 'institucion_no_encontrada' && error.codigo !== 'institucion_no_disponible' ? (
        <Boton variante="secundario" onClick={alReintentar}>
          Reintentar
        </Boton>
      ) : null}
      <a href="https://mesadepartesvirtual.win" className="min-h-11 py-2 text-base text-lacre underline">
        Ir a mesadepartesvirtual.win
      </a>
    </main>
  )
}
