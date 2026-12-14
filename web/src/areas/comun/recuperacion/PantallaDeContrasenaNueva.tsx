/*
 * Pantalla 20: crear la contraseña nueva con el enlace de recuperación (T115, FR-019). El token llega en el fragmento de la
 * dirección (`/restablecer-contrasena#token=...`): se lee una sola vez, se borra de la barra de direcciones y viaja únicamente en
 * el cuerpo de la solicitud; nunca se guarda. Al guardar la contraseña nueva se cierran todas las sesiones abiertas de la cuenta.
 */
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { CircleCheck } from 'lucide-react'
import { useForm } from 'react-hook-form'
import { Link } from 'react-router'
import { z } from 'zod'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import { useTokenDelFragmento } from '../../../api/tokenEnFragmento'
import { Aviso, Boton, CampoDeContrasena, Filete } from '../../../componentes'
import { CONTRASENA_LONGITUD_MAXIMA, CONTRASENA_LONGITUD_MINIMA, MENSAJES_DE_CONTRASENA } from '../../../reglasDelServidor'
import { RUTAS } from '../../../rutas/areas'

const esquema = z
  .object({
    contrasena: z
      .string()
      .min(CONTRASENA_LONGITUD_MINIMA, MENSAJES_DE_CONTRASENA.corta)
      .max(CONTRASENA_LONGITUD_MAXIMA, MENSAJES_DE_CONTRASENA.larga),
    repetir: z.string(),
  })
  .refine((datos) => datos.contrasena === datos.repetir, { path: ['repetir'], message: 'Las contraseñas no coinciden.' })
type Datos = z.infer<typeof esquema>

export interface PropiedadesDeContrasenaNueva {
  cliente?: typeof clienteDeApi
}

export function PantallaDeContrasenaNueva({ cliente = clienteDeApi }: PropiedadesDeContrasenaNueva) {
  const token = useTokenDelFragmento()
  const { register, handleSubmit, formState } = useForm<Datos>({ resolver: zodResolver(esquema) })
  const guardar = useMutation({
    mutationFn: (datos: Datos) =>
      resolver(cliente.POST('/auth/contrasena/restablecer', { body: { token: token ?? '', contrasenaNueva: datos.contrasena } })),
  })

  const enlaceVencido = guardar.error instanceof ErrorDeApi && guardar.error.codigo === 'token_invalido'
  if (token === null || enlaceVencido) {
    return <EnlaceSinValidez mensaje={mensajeParaCodigo('token_invalido')} />
  }

  if (guardar.isSuccess) {
    return (
      <div className="flex flex-col items-center gap-4 text-center">
        <CircleCheck aria-hidden="true" className="size-10 text-cuero-verde" />
        <h1 className="font-titulo text-2xl">Contraseña actualizada</h1>
        <p className="text-base leading-relaxed text-tinta-suave">
          Ya puede usar su contraseña nueva. Por su seguridad cerramos todas sus sesiones abiertas. Inicie sesión de nuevo.
        </p>
        <Boton asChild anchoCompleto>
          <Link to={RUTAS.administrado.ingresar}>Iniciar sesión</Link>
        </Boton>
      </div>
    )
  }

  const error = guardar.error
  const errorDeLaContrasena = error instanceof ErrorDeApi && error.codigo === 'contrasena_insegura' ? error.message : undefined
  const errorGeneral = error !== null && errorDeLaContrasena === undefined

  return (
    <div className="flex flex-col gap-4">
      <h1 className="text-center font-titulo text-2xl">Cree su contraseña nueva</h1>
      <Filete />
      <form noValidate onSubmit={handleSubmit((datos) => guardar.mutate(datos))} className="flex flex-col gap-4">
        <ul className="list-disc space-y-1 pl-6 text-base text-tinta-suave">
          <li>{`${MENSAJES_DE_CONTRASENA.rango} No hace falta usar mayúsculas ni símbolos. Puede escribir una frase.`}</li>
          <li>No debe ser una contraseña común ni contener su DNI.</li>
        </ul>
        <Aviso tono="nota">
          <p>Al guardarla se cerrarán todas sus sesiones abiertas y tendrá que iniciar sesión de nuevo.</p>
        </Aviso>
        {errorGeneral ? <Aviso tono="error">{error instanceof ErrorDeApi ? error.message : mensajeParaCodigo(undefined)}</Aviso> : null}
        <CampoDeContrasena
          etiqueta="Contraseña nueva"
          autoComplete="new-password"
          error={formState.errors.contrasena?.message ?? errorDeLaContrasena}
          {...register('contrasena')}
        />
        <CampoDeContrasena
          etiqueta="Repita la contraseña nueva"
          autoComplete="new-password"
          error={formState.errors.repetir?.message}
          {...register('repetir')}
        />
        <Boton type="submit" anchoCompleto cargando={guardar.isPending}>
          Guardar contraseña nueva
        </Boton>
      </form>
    </div>
  )
}

function EnlaceSinValidez({ mensaje }: { mensaje: string }) {
  return (
    <div className="flex flex-col gap-4">
      <h1 className="text-center font-titulo text-2xl">El enlace ya no sirve</h1>
      <Filete />
      <Aviso tono="error">{mensaje}</Aviso>
      <Boton asChild anchoCompleto>
        <Link to={RUTAS.administrado.olvideContrasena}>Solicitar un enlace nuevo</Link>
      </Boton>
    </div>
  )
}
