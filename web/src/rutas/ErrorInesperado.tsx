/*
 * Pantalla 34: error inesperado (T163, RNF-16). Sustituye a la pantalla técnica del router (en inglés y con la pila) cuando una
 * ruta falla al dibujarse. Dice en español qué pasó y qué hacer, sin la pila ni detalles técnicos; el detalle solo se escribe en
 * la consola durante el desarrollo. Se usa como `errorElement` de la raíz de cada acceso, por eso no depende de ningún contexto.
 */
import { useEffect } from 'react'
import { Link, useLocation, useNavigate, useRouteError } from 'react-router'
import { Boton } from '../componentes'

export interface PropiedadesDelErrorInesperado {
  /** Inicio del acceso al que vuelve la persona (portada de la institución o inicio de la plataforma). */
  inicio: string
}

export function ErrorInesperado({ inicio }: PropiedadesDelErrorInesperado) {
  const error = useRouteError()
  const navegar = useNavigate()
  const ubicacion = useLocation()

  useEffect(() => {
    if (import.meta.env.DEV) {
      console.error('Error inesperado en la pantalla (solo se muestra en desarrollo):', error)
    }
  }, [error])

  // Navegar a la misma dirección crea una ubicación nueva: el router descarta el error y vuelve a dibujar la ruta.
  const reintentar = () => void navegar(`${ubicacion.pathname}${ubicacion.search}${ubicacion.hash}`, { replace: true })

  return (
    <main className="mx-auto flex min-h-screen w-full max-w-md flex-col justify-center gap-4 px-5 py-10">
      <h1 className="font-titulo text-2xl">Algo salió mal</h1>
      <p role="alert" className="text-lg leading-relaxed">
        No pudimos mostrar esta página por un problema inesperado. Lo que usted ya guardó no se perdió.
      </p>
      <p className="text-base leading-relaxed text-tinta-suave">
        Pruebe de nuevo. Si el problema continúa, vuelva al inicio o inténtelo en unos minutos.
      </p>
      <div className="mt-2 flex flex-col gap-3">
        <Boton anchoCompleto onClick={reintentar}>
          Intentar de nuevo
        </Boton>
        <Boton asChild variante="secundario" anchoCompleto>
          <Link to={inicio}>Volver al inicio</Link>
        </Boton>
      </div>
    </main>
  )
}
