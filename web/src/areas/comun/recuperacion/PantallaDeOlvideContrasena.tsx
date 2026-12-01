/*
 * Pantalla 10: olvidé mi contraseña (T115, FR-019). La respuesta es siempre la misma, exista o no el correo: la pantalla nunca
 * dice si la cuenta existe. El enlace de recuperación llega por correo, vale 30 minutos y es de un solo uso.
 */
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { MailCheck } from 'lucide-react'
import { useForm } from 'react-hook-form'
import { Link } from 'react-router'
import { z } from 'zod'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import { Aviso, Boton, CampoDeFormulario, Filete } from '../../../componentes'
import { RUTAS } from '../../../rutas/areas'

const esquema = z.object({
  correo: z.string().trim().pipe(z.email('Escriba un correo electrónico válido.')),
})
type Datos = z.infer<typeof esquema>

export interface PropiedadesDeOlvideContrasena {
  cliente?: typeof clienteDeApi
}

export function PantallaDeOlvideContrasena({ cliente = clienteDeApi }: PropiedadesDeOlvideContrasena) {
  const { register, handleSubmit, formState } = useForm<Datos>({ resolver: zodResolver(esquema) })
  const solicitar = useMutation({
    mutationFn: (datos: Datos) => resolver(cliente.POST('/auth/contrasena/olvide', { body: { correo: datos.correo } })),
  })

  return (
    <div className="flex flex-col gap-4">
      <h1 className="text-center font-titulo text-2xl">Recupere su contraseña</h1>
      <Filete />
      {solicitar.isSuccess ? (
        <div className="flex flex-col gap-4">
          <div role="status" className="flex flex-col items-center gap-3 rounded-tarjeta border border-filete bg-papel-claro p-4 text-center">
            <MailCheck aria-hidden="true" className="size-8 text-cuero-verde" />
            <p className="text-base leading-relaxed">
              Si el correo está registrado, le enviamos un enlace para crear una contraseña nueva. El enlace vale 30 minutos y solo
              se puede usar una vez. Revise también la carpeta de correo no deseado.
            </p>
          </div>
          <p className="text-center text-base text-tinta-suave">¿No llegó? Espere unos minutos y vuelva a solicitarlo desde esta pantalla.</p>
        </div>
      ) : (
        <form noValidate onSubmit={handleSubmit((datos) => solicitar.mutate(datos))} className="flex flex-col gap-4">
          <p className="text-base leading-relaxed text-tinta-suave">
            Escriba el correo con el que creó su cuenta. Si está registrado, le enviaremos un enlace para crear una contraseña nueva.
          </p>
          {solicitar.error !== null ? (
            <Aviso tono="error">{solicitar.error instanceof ErrorDeApi ? solicitar.error.message : mensajeParaCodigo(undefined)}</Aviso>
          ) : null}
          <CampoDeFormulario
            etiqueta="Correo electrónico"
            type="email"
            autoComplete="email"
            error={formState.errors.correo?.message}
            {...register('correo')}
          />
          <Boton type="submit" anchoCompleto cargando={solicitar.isPending}>
            Enviar enlace
          </Boton>
        </form>
      )}
      <p className="text-center text-base">
        <Link to={RUTAS.administrado.ingresar} className="inline-block min-h-11 py-2 text-lacre underline">
          Volver a iniciar sesión
        </Link>
      </p>
    </div>
  )
}
