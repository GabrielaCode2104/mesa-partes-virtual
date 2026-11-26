/*
 * Cerrar sesión (T146, FR-018). Botón compartido del encabezado de la plataforma y de Mi cuenta (pantalla 11): llama a
 * `POST /auth/cerrar-sesion`, descarta la caché de consultas para que no quede ningún dato de la sesión anterior y lleva
 * a `/ingresar` del mismo acceso. Si la llamada falla, la persona no abandona la pantalla (podría creer que cerró una sesión
 * que sigue abierta): se informa el error y se puede reintentar.
 */
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useNavigate } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { Aviso, Boton, type PropiedadesDelBoton } from '../../../componentes'
import { RUTAS } from '../../../rutas/areas'

export interface PropiedadesDelBotonDeCerrarSesion extends Pick<PropiedadesDelBoton, 'variante' | 'anchoCompleto' | 'className'> {
  cliente?: typeof clienteDeApi
}

export function BotonDeCerrarSesion({ cliente = clienteDeApi, variante = 'secundario', ...estilo }: PropiedadesDelBotonDeCerrarSesion) {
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
    <div className="flex flex-col gap-2">
      <Boton variante={variante} cargando={cerrar.isPending} onClick={() => cerrar.mutate()} {...estilo}>
        Cerrar sesión
      </Boton>
      {cerrar.isError ? (
        <Aviso tono="error">
          <p>No pudimos cerrar la sesión. Revise su conexión e inténtelo de nuevo.</p>
        </Aviso>
      ) : null}
    </div>
  )
}
