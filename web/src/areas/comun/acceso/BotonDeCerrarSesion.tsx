/*
 * Cerrar sesión (T146, FR-018). Botón compartido del encabezado de la plataforma y de Mi cuenta (pantalla 11): llama a
 * `POST /auth/cerrar-sesion`, descarta la caché de consultas para que no quede ningún dato de la sesión anterior y lleva
 * a `/ingresar` del mismo acceso. Si la llamada falla, la persona no abandona la pantalla (podría creer que cerró una sesión
 * que sigue abierta): se informa el error y se puede reintentar.
 */
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { LogOut } from 'lucide-react'
import { useNavigate } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { Aviso, Boton, type PropiedadesDelBoton } from '../../../componentes'
import { cn } from '../../../componentes/cn'
import { RUTAS } from '../../../rutas/areas'

export interface PropiedadesDelBotonDeCerrarSesion extends Pick<PropiedadesDelBoton, 'variante' | 'anchoCompleto' | 'className'> {
  cliente?: typeof clienteDeApi
  /**
   * Versión del encabezado (RNF-17, versión 25 del lienzo): no se parte nunca; en celular es compacto, con el ícono de salida y
   * «Salir», y en escritorio dice «Cerrar sesión». Siempre se llama «Cerrar sesión» para los lectores de pantalla.
   */
  compacto?: boolean
}

export function BotonDeCerrarSesion({ cliente = clienteDeApi, variante = 'secundario', compacto = false, ...estilo }: PropiedadesDelBotonDeCerrarSesion) {
  const navegar = useNavigate()
  const consultas = useQueryClient()
  const cerrar = useMutation({
    mutationFn: () => resolver(cliente.POST('/auth/cerrar-sesion')),
    onSuccess: () => {
      consultas.clear()
      void navegar(RUTAS.administrado.ingresar, { replace: true })
    },
  })

  return (
    <div className={cn('flex flex-col gap-2', compacto && 'relative')}>
      {compacto ? (
        <Boton
          variante={variante}
          cargando={cerrar.isPending}
          onClick={() => cerrar.mutate()}
          aria-label="Cerrar sesión"
          {...estilo}
          className={cn('shrink-0 whitespace-nowrap px-3 md:px-5', estilo.className)}
        >
          <LogOut aria-hidden="true" className="size-5" />
          <span className="md:hidden">Salir</span>
          <span className="hidden md:inline">Cerrar sesión</span>
        </Boton>
      ) : (
        <Boton variante={variante} cargando={cerrar.isPending} onClick={() => cerrar.mutate()} {...estilo}>
          Cerrar sesión
        </Boton>
      )}
      {cerrar.isError ? (
        // En el encabezado el mensaje flota bajo el botón (ancho propio y con saltos de línea) para no deformar la fila.
        <Aviso tono="error" className={compacto ? 'absolute right-0 top-full z-10 mt-2 w-64 whitespace-normal' : ''}>
          <p>No pudimos cerrar la sesión. Revise su conexión e inténtelo de nuevo.</p>
        </Aviso>
      ) : null}
    </div>
  )
}
