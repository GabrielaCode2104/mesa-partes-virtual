/*
 * Pantallas 11 y 21: Mi cuenta (T115, FR-045, FR-021). Muestra la identidad y el contacto de la persona enmascarados y de solo
 * lectura (el celular es de contacto y opcional, enmienda 30), el estado de la verificación en dos pasos (con el camino para
 * activarla) y el cambio de contraseña. Cambiar el correo o el celular y pedir la corrección del DNI o de los nombres están diferidos (FR-041, FR-046) y no se ofrecen. Desactivar el
 * segundo factor (T157, P074, pantalla 32 del lienzo) solo se ofrece al administrado que lo tiene activo; al personal y a los
 * superadministradores, para quienes es obligatorio, no se les muestra.
 */
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { Link, Navigate } from 'react-router'
import { z } from 'zod'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import type { components } from '../../../api/esquema'
import { Aviso, Boton, CampoDeContrasena, CampoDeFormulario, Sello, Tarjeta } from '../../../componentes'
import { CONTRASENA_LONGITUD_MAXIMA, CONTRASENA_LONGITUD_MINIMA, MENSAJES_DE_CONTRASENA } from '../../../reglasDelServidor'
import { RUTAS } from '../../../rutas/areas'
import { normalizarCodigoDeAplicacion } from '../../comun/acceso/codigos'

type Cuenta = components['schemas']['Cuenta']

const CLAVE_DE_LA_CUENTA = ['cuenta', 'actual'] as const

export interface PropiedadesDeMiCuenta {
  cliente?: typeof clienteDeApi
}

export function PantallaDeMiCuenta({ cliente = clienteDeApi }: PropiedadesDeMiCuenta) {
  const consulta = useQuery({
    queryKey: CLAVE_DE_LA_CUENTA,
    queryFn: () => resolver(cliente.GET('/cuenta')),
  })

  if (consulta.error instanceof ErrorDeApi && consulta.error.codigo === 'no_autenticado') {
    return <Navigate to={RUTAS.administrado.ingresar} replace />
  }

  return (
    <div className="flex max-w-2xl flex-col gap-5">
      <h1 className="font-titulo text-2xl">Mi cuenta</h1>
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
      {consulta.data !== undefined ? (
        <>
          <MisDatos cuenta={consulta.data} />
          <VerificacionEnDosPasos cuenta={consulta.data} />
          <CambiarContrasena cuenta={consulta.data} cliente={cliente} />
        </>
      ) : null}
    </div>
  )
}

function Seccion({ titulo, children }: { titulo: string; children: React.ReactNode }) {
  return (
    <Tarjeta titulo={titulo} className="flex flex-col gap-3">
      {children}
    </Tarjeta>
  )
}

function Dato({ etiqueta, valor }: { etiqueta: string; valor: string }) {
  return (
    <div className="flex flex-col">
      <dt className="text-sm text-tinta-tenue">{etiqueta}</dt>
      <dd className="text-base">{valor}</dd>
    </div>
  )
}

function MisDatos({ cuenta }: { cuenta: Cuenta }) {
  return (
    <Seccion titulo="Mis datos">
      <dl className="flex flex-col gap-3">
        <Dato etiqueta="Nombres" valor={cuenta.nombres} />
        <Dato etiqueta="DNI" valor={cuenta.dniEnmascarado} />
        <Dato etiqueta="Correo electrónico" valor={cuenta.correoEnmascarado} />
        {/* Enmienda 30: celular de contacto opcional y sin verificar. */}
        <Dato etiqueta="Celular de contacto" valor={cuenta.celularEnmascarado ?? 'No registrado'} />
      </dl>
      {/* T512: un superadministrador no pertenece a ninguna institución, así que no hay a quién acudir. */}
      <p className="text-sm text-tinta-suave">
        {cuenta.roles.includes('superadministrador')
          ? 'Estos datos se muestran protegidos y no se pueden cambiar desde aquí.'
          : 'Estos datos se muestran protegidos y no se pueden cambiar desde aquí. Si alguno es incorrecto, comuníquese con la institución.'}
      </p>
    </Seccion>
  )
}

function VerificacionEnDosPasos({ cuenta }: { cuenta: Cuenta }) {
  const obligatoria = cuenta.segundoFactorObligatorio === true

  return (
    <Seccion titulo="Verificación en dos pasos">
      <div className="flex items-center gap-3">
        <Sello tono={cuenta.segundoFactorActivo ? 'positivo' : 'aviso'}>{cuenta.segundoFactorActivo ? 'Activada' : 'No activada'}</Sello>
      </div>
      {obligatoria ? (
        <p className="text-base leading-relaxed text-tinta-suave">Esta verificación es obligatoria para su cuenta y no se puede desactivar.</p>
      ) : null}
      {cuenta.segundoFactorActivo ? (
        <>
          <p className="text-base leading-relaxed text-tinta-suave">
            Al iniciar sesión le pediremos el código de su aplicación autenticadora. Si la pierde, use uno de sus códigos de recuperación.
          </p>
          {obligatoria ? null : (
            <Boton asChild variante="secundario" anchoCompleto>
              <Link to={RUTAS.administrado.desactivarSegundoFactor} aria-label="Desactivar la verificación en dos pasos">
                Desactivar
              </Link>
            </Boton>
          )}
        </>
      ) : (
        <>
          <p className="text-base leading-relaxed text-tinta-suave">
            Agregue una capa más de seguridad. Además de su contraseña, le pediremos un código de una aplicación autenticadora en su
            celular.
          </p>
          <Boton asChild variante="secundario" anchoCompleto>
            <Link to={RUTAS.administrado.configurarSegundoFactor}>Activar la verificación en dos pasos</Link>
          </Boton>
        </>
      )}
    </Seccion>
  )
}

const esquemaBase = z.object({
  contrasenaActual: z.string().min(1, 'Escriba su contraseña actual.'),
  contrasenaNueva: z
    .string()
    .min(CONTRASENA_LONGITUD_MINIMA, MENSAJES_DE_CONTRASENA.corta)
    .max(CONTRASENA_LONGITUD_MAXIMA, MENSAJES_DE_CONTRASENA.larga),
  repetir: z.string(),
  codigo: z.string().optional(),
})
const SEIS_DIGITOS = /^[0-9]{6}$/

type Datos = z.infer<typeof esquemaBase>

/**
 * Cambiar la contraseña (pantallas 11 y 21, versión 28 del lienzo, P079, T165). Al cargar solo se ve el botón: el formulario se
 * monta al pulsarlo, con los tres campos vacíos, para que el navegador no autocomplete la contraseña actual al abrir la página ni
 * parezca que el sistema la muestra. Al terminar con éxito el formulario se desmonta y queda el aviso.
 */
function CambiarContrasena({ cuenta, cliente }: { cuenta: Cuenta; cliente: typeof clienteDeApi }) {
  const [abierto, setAbierto] = useState(false)
  const [cambiada, setCambiada] = useState(false)

  if (abierto) {
    return (
      <FormularioDeContrasena
        cuenta={cuenta}
        cliente={cliente}
        alCancelar={() => setAbierto(false)}
        alTerminar={() => {
          setAbierto(false)
          setCambiada(true)
        }}
      />
    )
  }

  return (
    <Seccion titulo="Contraseña">
      {cambiada ? (
        <p role="status" className="text-base font-semibold text-cuero-verde">
          Contraseña cambiada. Cerramos sus demás sesiones y le enviamos un aviso a su correo.
        </p>
      ) : null}
      <Boton
        variante="secundario"
        anchoCompleto
        onClick={() => {
          setCambiada(false)
          setAbierto(true)
        }}
      >
        Cambiar la contraseña
      </Boton>
    </Seccion>
  )
}

interface PropiedadesDelFormulario {
  cuenta: Cuenta
  cliente: typeof clienteDeApi
  alCancelar: () => void
  alTerminar: () => void
}

function FormularioDeContrasena({ cuenta, cliente, alCancelar, alTerminar }: PropiedadesDelFormulario) {
  const pideCodigo = cuenta.segundoFactorActivo
  const esquema = esquemaBase
    .refine((datos) => datos.contrasenaNueva === datos.repetir, { path: ['repetir'], message: 'Las contraseñas no coinciden.' })
    .refine((datos) => !pideCodigo || SEIS_DIGITOS.test(normalizarCodigoDeAplicacion(datos.codigo ?? '')), {
      path: ['codigo'],
      message: 'El código debe tener 6 dígitos.',
    })
  const { register, handleSubmit, formState, setError } = useForm<Datos>({
    resolver: zodResolver(esquema),
    defaultValues: { contrasenaActual: '', contrasenaNueva: '', repetir: '', codigo: '' },
  })
  const cambiar = useMutation({
    mutationFn: (datos: Datos) =>
      resolver(
        cliente.PUT('/cuenta/contrasena', {
          body: {
            contrasenaActual: datos.contrasenaActual,
            contrasenaNueva: datos.contrasenaNueva,
            ...(pideCodigo ? { codigoSegundoFactor: normalizarCodigoDeAplicacion(datos.codigo ?? '') } : {}),
          },
        }),
      ),
    onSuccess: alTerminar,
    onError: (error) => {
      if (!(error instanceof ErrorDeApi)) {
        return
      }
      // Cada código de la API se muestra junto al campo que corresponde; el de la contraseña actual no habla del DNI.
      if (error.codigo === 'credenciales_invalidas') {
        setError('contrasenaActual', { message: 'La contraseña actual no es correcta. Revísela e inténtelo de nuevo.' })
      } else if (error.codigo === 'codigo_invalido') {
        setError('codigo', { message: error.message })
      } else if (error.codigo === 'contrasena_insegura') {
        setError('contrasenaNueva', { message: error.message })
      }
    },
  })

  const errorGeneral =
    cambiar.error !== null &&
    !(cambiar.error instanceof ErrorDeApi && ['credenciales_invalidas', 'codigo_invalido', 'contrasena_insegura'].includes(cambiar.error.codigo))

  return (
    <Seccion titulo="Cambiar la contraseña">
      <form noValidate onSubmit={handleSubmit((datos) => cambiar.mutate(datos))} className="flex flex-col gap-4">
        <Aviso tono="nota">
          <p>
            Al cambiarla se cerrarán sus demás sesiones abiertas y le enviaremos un aviso a su correo. Esta sesión sigue abierta.
          </p>
        </Aviso>
        {errorGeneral ? (
          <Aviso tono="error">{cambiar.error instanceof ErrorDeApi ? cambiar.error.message : mensajeParaCodigo(undefined)}</Aviso>
        ) : null}
        <CampoDeContrasena
          etiqueta="Contraseña actual"
          autoComplete="off"
          error={formState.errors.contrasenaActual?.message}
          {...register('contrasenaActual')}
        />
        <CampoDeContrasena
          etiqueta="Contraseña nueva"
          autoComplete="new-password"
          ayuda={`${MENSAJES_DE_CONTRASENA.rango} Puede ser una frase. No debe ser común ni contener su DNI.`}
          error={formState.errors.contrasenaNueva?.message}
          {...register('contrasenaNueva')}
        />
        <CampoDeContrasena
          etiqueta="Repita la contraseña nueva"
          autoComplete="new-password"
          error={formState.errors.repetir?.message}
          {...register('repetir')}
        />
        {pideCodigo ? (
          <CampoDeFormulario
            etiqueta="Código de la aplicación autenticadora"
            ayuda="Escriba el código de 6 dígitos que muestra la aplicación."
            inputMode="numeric"
            autoComplete="one-time-code"
            maxLength={7}
            error={formState.errors.codigo?.message}
            {...register('codigo')}
          />
        ) : null}
        <Boton type="submit" anchoCompleto cargando={cambiar.isPending}>
          Cambiar contraseña
        </Boton>
        <Boton type="button" variante="secundario" anchoCompleto onClick={alCancelar}>
          Cancelar
        </Boton>
      </form>
    </Seccion>
  )
}
