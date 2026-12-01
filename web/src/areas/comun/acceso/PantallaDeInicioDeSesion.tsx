/*
 * Pantalla 5: inicio de sesión (T073, FR-018, FR-020). El mensaje de error es el mismo para un DNI inexistente y para una
 * contraseña incorrecta: no revela si la cuenta existe. El resultado de la API decide el paso siguiente.
 */
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { z } from 'zod'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { destinoTrasSesion } from '../../../api/sesion'
import { Aviso, Boton, CampoDeContrasena, CampoDeFormulario, Filete } from '../../../componentes'
import { enlaceDisponible, RUTAS } from '../../../rutas/areas'

const esquema = z.object({
  dni: z.string().regex(/^[0-9]{8}$/, 'El DNI debe tener 8 dígitos.'),
  contrasena: z.string().min(1, 'Escriba su contraseña.'),
})
type Datos = z.infer<typeof esquema>

export interface PropiedadesDeInicioDeSesion {
  cliente?: typeof clienteDeApi
  /** Título de la pantalla; la plataforma usa uno propio. */
  titulo?: string
  /** Muestra el enlace para crear una casilla (no aplica a la plataforma). */
  conRegistro?: boolean
}

export function PantallaDeInicioDeSesion({
  cliente = clienteDeApi,
  titulo = 'Ingrese a su casilla',
  conRegistro = true,
}: PropiedadesDeInicioDeSesion) {
  const navegar = useNavigate()
  const { register, handleSubmit, formState } = useForm<Datos>({ resolver: zodResolver(esquema) })
  const iniciar = useMutation({
    mutationFn: (datos: Datos) => resolver(cliente.POST('/auth/iniciar-sesion', { body: datos })),
    onSuccess: (sesion) => {
      void navegar(destinoTrasSesion(sesion))
    },
  })

  return (
    <div className="flex flex-col gap-4">
      <h1 className="text-center font-titulo text-2xl">{titulo}</h1>
      <Filete />
      <form noValidate onSubmit={handleSubmit((datos) => iniciar.mutate(datos))} className="flex flex-col gap-4">
        {iniciar.error instanceof ErrorDeApi ? <Aviso tono="error">{iniciar.error.message}</Aviso> : null}
        <CampoDeFormulario
          etiqueta="DNI"
          inputMode="numeric"
          autoComplete="username"
          maxLength={8}
          error={formState.errors.dni?.message}
          {...register('dni')}
        />
        <div className="flex flex-col gap-2">
          <CampoDeContrasena
            etiqueta="Contraseña"
            autoComplete="current-password"
            error={formState.errors.contrasena?.message}
            {...register('contrasena')}
          />
          {enlaceDisponible(RUTAS.administrado.olvideContrasena) ? (
            <Link to={RUTAS.administrado.olvideContrasena} className="self-end text-base text-lacre underline">
              ¿Olvidó su contraseña?
            </Link>
          ) : null}
        </div>
        <Boton type="submit" anchoCompleto cargando={iniciar.isPending}>
          Ingresar
        </Boton>
      </form>
      {conRegistro && enlaceDisponible(RUTAS.administrado.registro) ? (
        <p className="text-center text-base text-tinta-suave">
          ¿Aún no tiene casilla?{' '}
          <Link to={RUTAS.administrado.registro} className="text-lacre underline">
            Crear mi casilla
          </Link>
        </p>
      ) : null}
      <p className="border-t border-filete pt-3 text-center text-sm text-tinta-tenue">
        Por su seguridad, la cuenta se bloquea temporalmente tras varios intentos fallidos.
      </p>
    </div>
  )
}
