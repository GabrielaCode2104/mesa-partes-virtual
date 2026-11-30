/*
 * Pantalla 32: desactivar la verificación en dos pasos desde Mi cuenta (T157, FR-021, P074; versión 26 del lienzo). Solo la ve el
 * administrado que la tiene activa: para el personal y los superadministradores es obligatoria y no se ofrece. Pide la
 * contraseña actual y un código de la aplicación (lo que exige `DELETE /cuenta/segundo-factor`); la API borra la clave y los
 * códigos de recuperación, lo audita y avisa por correo.
 */
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { Link, Navigate } from 'react-router'
import { z } from 'zod'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import { Aviso, Boton, CampoDeContrasena, CampoDeFormulario, Tarjeta } from '../../../componentes'
import { RUTAS } from '../../../rutas/areas'
import { normalizarCodigoDeAplicacion } from '../../comun/acceso/codigos'

const CLAVE_DE_LA_CUENTA = ['cuenta', 'actual'] as const
const SEIS_DIGITOS = /^[0-9]{6}$/
const CODIGOS_DE_CAMPO = ['credenciales_invalidas', 'codigo_invalido']

const esquema = z
  .object({
    contrasenaActual: z.string().min(1, 'Escriba su contraseña actual.'),
    codigo: z.string(),
  })
  .refine((datos) => SEIS_DIGITOS.test(normalizarCodigoDeAplicacion(datos.codigo)), {
    path: ['codigo'],
    message: 'El código debe tener 6 dígitos.',
  })

type Datos = z.infer<typeof esquema>

export interface PropiedadesDeDesactivarSegundoFactor {
  cliente?: typeof clienteDeApi
}

export function PantallaDeDesactivarSegundoFactor({ cliente = clienteDeApi }: PropiedadesDeDesactivarSegundoFactor) {
  const clienteDeConsultas = useQueryClient()
  const consulta = useQuery({
    queryKey: CLAVE_DE_LA_CUENTA,
    queryFn: () => resolver(cliente.GET('/cuenta')),
  })
  const { register, handleSubmit, formState, setError } = useForm<Datos>({ resolver: zodResolver(esquema) })
  const desactivar = useMutation({
    mutationFn: (datos: Datos) =>
      resolver(
        cliente.DELETE('/cuenta/segundo-factor', {
          body: { contrasenaActual: datos.contrasenaActual, codigo: normalizarCodigoDeAplicacion(datos.codigo) },
        }),
      ),
    onSuccess: () => clienteDeConsultas.invalidateQueries({ queryKey: CLAVE_DE_LA_CUENTA }),
    onError: (error) => {
      if (!(error instanceof ErrorDeApi)) {
        return
      }
      if (error.codigo === 'credenciales_invalidas') {
        setError('contrasenaActual', { message: 'La contraseña actual no es correcta. Revísela e inténtelo de nuevo.' })
      } else if (error.codigo === 'codigo_invalido') {
        setError('codigo', { message: error.message })
      }
    },
  })

  if (consulta.error instanceof ErrorDeApi && consulta.error.codigo === 'no_autenticado') {
    return <Navigate to={RUTAS.administrado.ingresar} replace />
  }

  const errorGeneral =
    desactivar.error !== null && !(desactivar.error instanceof ErrorDeApi && CODIGOS_DE_CAMPO.includes(desactivar.error.codigo))
  const mensajeGeneral =
    desactivar.error instanceof ErrorDeApi
      ? desactivar.error.codigo === 'segundo_factor_obligatorio'
        ? 'La verificación en dos pasos es obligatoria para su cuenta y no se puede desactivar.'
        : desactivar.error.message
      : mensajeParaCodigo(undefined)

  return (
    <div className="flex flex-col gap-5">
      <h1 className="font-titulo text-2xl">Desactivar verificación en dos pasos</h1>
      {consulta.isPending ? (
        <p role="status" aria-busy="true" className="py-6 text-center text-base">
          Cargando su cuenta…
        </p>
      ) : null}
      {consulta.isError ? (
        <Aviso tono="error">
          <p>{consulta.error instanceof ErrorDeApi ? consulta.error.message : mensajeParaCodigo(undefined)}</p>
          <Boton variante="secundario" className="mt-2" onClick={() => void consulta.refetch()}>
            Reintentar
          </Boton>
        </Aviso>
      ) : null}

      {desactivar.isSuccess ? (
        <Tarjeta titulo="Verificación desactivada" className="flex flex-col gap-3">
          <p role="status" className="text-base font-semibold text-cuero-verde">
            Verificación en dos pasos desactivada. Le enviamos un aviso a su correo. Si no fue usted, cambie su contraseña de inmediato.
          </p>
          <p className="text-sm text-tinta-suave">El cambio queda registrado en la auditoría.</p>
          <Boton asChild anchoCompleto>
            <Link to={RUTAS.administrado.cuenta}>Volver a Mi cuenta</Link>
          </Boton>
        </Tarjeta>
      ) : null}

      {!desactivar.isSuccess && consulta.data?.segundoFactorObligatorio === true ? (
        <Tarjeta titulo="No se puede desactivar" className="flex flex-col gap-3">
          <p className="text-base leading-relaxed">
            La verificación en dos pasos es obligatoria para su cuenta y no se puede desactivar.
          </p>
          <Boton asChild variante="secundario" anchoCompleto>
            <Link to={RUTAS.administrado.cuenta}>Volver a Mi cuenta</Link>
          </Boton>
        </Tarjeta>
      ) : null}

      {!desactivar.isSuccess && consulta.data?.segundoFactorObligatorio !== true && consulta.data?.segundoFactorActivo === false ? (
        <Tarjeta titulo="Ya está desactivada" className="flex flex-col gap-3">
          <p className="text-base leading-relaxed">La verificación en dos pasos ya está desactivada en su cuenta. No hay nada que hacer.</p>
          <Boton asChild variante="secundario" anchoCompleto>
            <Link to={RUTAS.administrado.cuenta}>Volver a Mi cuenta</Link>
          </Boton>
        </Tarjeta>
      ) : null}

      {!desactivar.isSuccess && consulta.data?.segundoFactorObligatorio !== true && consulta.data?.segundoFactorActivo === true ? (
        <form noValidate onSubmit={handleSubmit((datos) => desactivar.mutate(datos))} className="flex flex-col gap-4">
          <Aviso tono="nota">
            <p>
              Su cuenta quedará protegida solo por la contraseña. Se borran la clave de la aplicación autenticadora y sus códigos de
              recuperación, y le enviamos un aviso a su correo. Puede volver a activarla cuando quiera.
            </p>
          </Aviso>
          {errorGeneral ? <Aviso tono="error">{mensajeGeneral}</Aviso> : null}
          <CampoDeContrasena
            etiqueta="Contraseña actual"
            autoComplete="current-password"
            error={formState.errors.contrasenaActual?.message}
            {...register('contrasenaActual')}
          />
          <CampoDeFormulario
            etiqueta="Código de la aplicación autenticadora"
            ayuda="Escriba el código de 6 dígitos que muestra la aplicación. Lo pedimos para confirmar que es usted."
            inputMode="numeric"
            autoComplete="one-time-code"
            maxLength={7}
            error={formState.errors.codigo?.message}
            {...register('codigo')}
          />
          <Boton type="submit" anchoCompleto cargando={desactivar.isPending}>
            Desactivar verificación en dos pasos
          </Boton>
          <Boton asChild variante="secundario" anchoCompleto>
            <Link to={RUTAS.administrado.cuenta}>Cancelar</Link>
          </Boton>
        </form>
      ) : null}
    </div>
  )
}
