/*
 * Pantalla 6: verificación en dos pasos (T073, FR-021, FR-022, FR-023). Acepta el código de 6 dígitos de la aplicación
 * autenticadora o, si se perdió la aplicación, un código de recuperación. La recuperación por autoservicio con espera de
 * 24 horas está diferida: quien perdió ambos pide a su institución que restablezca el segundo factor.
 */
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { LockKeyhole } from 'lucide-react'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { useNavigate } from 'react-router'
import { z } from 'zod'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { destinoTrasSesion, type SesionActual } from '../../../api/sesion'
import { Aviso, Boton, CampoDeFormulario } from '../../../componentes'
import { normalizarCodigoDeAplicacion, normalizarCodigoDeRecuperacion } from './codigos'

const esquemaDeAplicacion = z.object({
  codigo: z.string().transform(normalizarCodigoDeAplicacion).pipe(z.string().regex(/^[0-9]{6}$/, 'El código debe tener 6 dígitos.')),
})
const esquemaDeRecuperacion = z.object({
  codigoRecuperacion: z
    .string()
    .transform(normalizarCodigoDeRecuperacion)
    .pipe(z.string().min(8, 'Escriba su código de recuperación completo.').max(16, 'El código de recuperación es demasiado largo.')),
})

export interface PropiedadesDeVerificacion {
  cliente?: typeof clienteDeApi
}

export function PantallaDeVerificacion({ cliente = clienteDeApi }: PropiedadesDeVerificacion) {
  const navegar = useNavigate()
  const [conRecuperacion, setConRecuperacion] = useState(false)
  const alTerminar = (sesion: SesionActual) => {
    void navegar(destinoTrasSesion(sesion))
  }

  return (
    <div className="flex flex-col gap-4">
      <div aria-hidden="true" className="mx-auto flex size-20 items-center justify-center rounded-full bg-papel-viejo text-tinta-sepia">
        <LockKeyhole className="size-9" strokeWidth={1.4} />
      </div>
      <h1 className="text-center font-titulo text-2xl">Verificación en dos pasos</h1>
      {conRecuperacion ? (
        <FormularioDeRecuperacion cliente={cliente} alTerminar={alTerminar} />
      ) : (
        <FormularioDeAplicacion cliente={cliente} alTerminar={alTerminar} />
      )}
      <div className="flex flex-col items-center gap-3 border-t border-filete pt-4 text-center">
        <button
          type="button"
          onClick={() => setConRecuperacion(!conRecuperacion)}
          className="min-h-11 text-base text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
        >
          {conRecuperacion ? 'Usar el código de la aplicación' : 'Usar un código de recuperación'}
        </button>
        <details className="w-full text-left">
          <summary className="min-h-11 cursor-pointer text-center text-base text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia">
            Solicite el restablecimiento a su institución
          </summary>
          <p className="mt-2 text-sm leading-relaxed text-tinta-tenue">
            Si perdió su aplicación y sus códigos de recuperación, pida que la administración de su institución restablezca
            su segundo factor. Si es administrador de la institución, el restablecimiento lo hace la plataforma a pedido de
            su institución. Después volverá a configurarlo al ingresar.
          </p>
        </details>
      </div>
    </div>
  )
}

interface PropiedadesDelFormulario {
  cliente: typeof clienteDeApi
  alTerminar: (sesion: SesionActual) => void
}

function FormularioDeAplicacion({ cliente, alTerminar }: PropiedadesDelFormulario) {
  const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(esquemaDeAplicacion) })
  const verificar = useMutation({
    mutationFn: (datos: z.output<typeof esquemaDeAplicacion>) =>
      resolver(cliente.POST('/auth/segundo-factor', { body: { codigo: datos.codigo } })),
    onSuccess: alTerminar,
  })

  return (
    <form noValidate onSubmit={handleSubmit((datos) => verificar.mutate(datos))} className="flex flex-col gap-4">
      <p className="text-center text-base text-tinta-suave">
        Abra su aplicación autenticadora y escriba el código de 6 dígitos de Mesa de Partes Virtual.
      </p>
      {verificar.error instanceof ErrorDeApi ? <Aviso tono="error">{verificar.error.message}</Aviso> : null}
      <CampoDeFormulario
        etiqueta="Código de la aplicación"
        inputMode="numeric"
        autoComplete="one-time-code"
        maxLength={7}
        error={formState.errors.codigo?.message}
        className="text-center text-2xl tracking-[0.4em]"
        {...register('codigo')}
      />
      <Boton type="submit" anchoCompleto cargando={verificar.isPending}>
        Confirmar
      </Boton>
    </form>
  )
}

function FormularioDeRecuperacion({ cliente, alTerminar }: PropiedadesDelFormulario) {
  const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(esquemaDeRecuperacion) })
  const recuperar = useMutation({
    mutationFn: (datos: z.output<typeof esquemaDeRecuperacion>) =>
      resolver(cliente.POST('/auth/segundo-factor/recuperacion', { body: { codigoRecuperacion: datos.codigoRecuperacion } })),
    onSuccess: alTerminar,
  })

  return (
    <form noValidate onSubmit={handleSubmit((datos) => recuperar.mutate(datos))} className="flex flex-col gap-4">
      <p className="text-center text-base text-tinta-suave">
        Escriba uno de los códigos de recuperación que guardó. Cada código sirve una sola vez y después deberá configurar su
        segundo factor de nuevo.
      </p>
      {recuperar.error instanceof ErrorDeApi ? <Aviso tono="error">{recuperar.error.message}</Aviso> : null}
      <CampoDeFormulario
        etiqueta="Código de recuperación"
        autoComplete="off"
        autoCapitalize="characters"
        spellCheck={false}
        maxLength={19}
        error={formState.errors.codigoRecuperacion?.message}
        className="text-center tracking-widest"
        {...register('codigoRecuperacion')}
      />
      <Boton type="submit" anchoCompleto cargando={recuperar.isPending}>
        Confirmar
      </Boton>
    </form>
  )
}
