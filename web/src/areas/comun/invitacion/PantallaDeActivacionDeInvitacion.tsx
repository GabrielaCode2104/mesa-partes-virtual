/*
 * Activación de una invitación de personal para una persona sin cuenta (T087, FR-001, FR-009, FR-013, FR-028; pantallas
 * 17 y 18 de T072). El token llega en el fragmento de la dirección (`/invitacion#token=...`): se lee una sola vez, se
 * borra de la barra de direcciones y solo viaja en el cuerpo de las solicitudes; nunca se guarda ni va en la dirección.
 *
 * Paso 1: DNI y celular, con el envío de un código al correo de la invitación y otro por SMS. Paso 2: ambos códigos y la
 * contraseña. Después la persona configura su segundo factor (obligatorio para el personal). La persona que ya tiene
 * cuenta (pantalla 19, T126) inicia sesión y activa el perfil con solo el token: ver `ActivacionConCuentaExistente`.
 */
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation, useQuery } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { useForm } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { z } from 'zod'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import type { components } from '../../../api/esquema'
import { borrarInvitacionPendiente, guardarInvitacionPendiente, leerInvitacionPendiente } from '../../../api/invitacionPendiente'
import { destinoTrasSesion } from '../../../api/sesion'
import { useTokenDelFragmento } from '../../../api/tokenEnFragmento'
import { AnchoDePantalla, Aviso, Boton, CampoDeContrasena, CampoDeFormulario } from '../../../componentes'
import { enlaceDisponible, RUTAS } from '../../../rutas/areas'
import { BotonDeCerrarSesion } from '../acceso/BotonDeCerrarSesion'

type Invitacion = components['schemas']['Invitacion']
type CodigosEnviados = components['schemas']['CodigosDeInvitacionEnviados']

const ROLES: Record<Invitacion['rol'], string> = {
  administrado: 'Administrado',
  mesa_partes: 'Mesa de partes',
  responsable_area: 'Responsable de área',
  director: 'Director',
  administrador_institucion: 'Administrador de la institución',
  superadministrador: 'Superadministrador',
}

const esquemaDeDatos = z.object({
  dni: z.string().regex(/^[0-9]{8}$/, 'El DNI debe tener 8 dígitos.'),
  celular: z.string().regex(/^9[0-9]{8}$/, 'El celular debe tener 9 dígitos y empezar con 9.'),
})
type DatosPersonales = z.infer<typeof esquemaDeDatos>

const seisDigitos = z
  .string()
  .transform((texto) => texto.replaceAll(' ', ''))
  .pipe(z.string().regex(/^[0-9]{6}$/, 'El código debe tener 6 dígitos.'))

const contrasenaValida = z
  .string()
  .min(12, 'La contraseña debe tener al menos 12 caracteres.')
  .max(128, 'La contraseña puede tener hasta 128 caracteres.')

const coincide = (datos: { contrasena: string; repetir: string }) => datos.contrasena === datos.repetir
const noCoincide = { path: ['repetir'], message: 'Las contraseñas no coinciden.' }

const esquemaDeCodigos = z
  .object({ codigoCorreo: seisDigitos, codigoCelular: seisDigitos, contrasena: contrasenaValida, repetir: z.string() })
  .refine(coincide, noCoincide)

/** Superadministrador (acceso de plataforma): DNI, celular y contraseña en un solo paso, sin códigos de verificación. */
const esquemaDePlataforma = esquemaDeDatos.extend({ contrasena: contrasenaValida, repetir: z.string() }).refine(coincide, noCoincide)

export interface PropiedadesDeLaActivacion {
  cliente?: typeof clienteDeApi
}

export function PantallaDeActivacionDeInvitacion({ cliente = clienteDeApi }: PropiedadesDeLaActivacion) {
  const delFragmento = useTokenDelFragmento()
  // T160: sin fragmento se usa el token que quedó guardado al pedir iniciar sesión (cuenta existente); un enlace nuevo lo reemplaza.
  const [token] = useState<string | null>(() => {
    if (delFragmento !== null) {
      borrarInvitacionPendiente()
      return delFragmento
    }
    return leerInvitacionPendiente()
  })
  const [datos, setDatos] = useState<DatosPersonales | null>(null)
  const [envio, setEnvio] = useState<CodigosEnviados | null>(null)
  const [invalidaPorAccion, setInvalidaPorAccion] = useState<ErrorDeApi | null>(null)

  // El token no entra en la clave de la consulta: así no queda en la caché ni en las herramientas de desarrollo.
  const consulta = useQuery({
    queryKey: ['invitacion', 'actual'],
    queryFn: () => resolver(cliente.POST('/invitaciones/consultar', { body: { token: token ?? '' } })),
    enabled: token !== null,
    staleTime: Infinity,
    refetchOnMount: false,
    retry: false,
  })

  // T160: una invitación que dejó de ser válida ya no necesita el token guardado.
  const dejoDeSerValida =
    invalidaPorAccion !== null || (consulta.isError && consulta.error instanceof ErrorDeApi && consulta.error.codigo === 'invitacion_invalida')
  useEffect(() => {
    if (dejoDeSerValida) {
      borrarInvitacionPendiente()
    }
  }, [dejoDeSerValida])

  if (token === null) {
    return <InvitacionNoValida mensaje={mensajeParaCodigo('invitacion_invalida')} />
  }
  if (invalidaPorAccion !== null) {
    return <InvitacionNoValida mensaje={invalidaPorAccion.message} />
  }
  if (consulta.isPending) {
    return (
      <p role="status" aria-busy="true" className="py-8 text-center text-base">
        Cargando su invitación…
      </p>
    )
  }
  if (consulta.isError) {
    const error = consulta.error
    return error instanceof ErrorDeApi && error.codigo === 'invitacion_invalida' ? (
      <InvitacionNoValida mensaje={error.message} />
    ) : (
      <Aviso tono="error">{error instanceof ErrorDeApi ? error.message : mensajeParaCodigo(undefined)}</Aviso>
    )
  }

  // La invitación de un superadministrador no pertenece a una institución: se activa en el acceso de plataforma (P052). La API
  // la manda en null, y una institución ausente se trata igual (T398).
  const invitacion = { ...consulta.data, institucion: consulta.data.institucion ?? null }
  const dePlataforma = invitacion.institucion === null
  const conCuentaExistente = invitacion.requiereSesion === true
  return (
    // RNF-31 (reglas 1 y 2, T420): desde 1024 px es una tarjeta angosta y centrada de 35 rem.
    <AnchoDePantalla ancho="formulario" className="flex flex-col gap-4 lg:gap-5 lg:rounded-tarjeta lg:border lg:border-filete lg:bg-pergamino lg:px-9 lg:py-8">
      <p className="text-xs font-semibold tracking-[0.15em] text-tinta-tenue">
        {conCuentaExistente
          ? 'INVITACIÓN PARA UNA CUENTA EXISTENTE'
          : dePlataforma
            ? 'ACTIVACIÓN DE LA PLATAFORMA'
            : envio === null
              ? 'PASO 1 DE 2 · SUS DATOS'
              : 'PASO 2 DE 2 · CÓDIGOS Y CONTRASEÑA'}
      </p>
      <h1 className="font-titulo text-2xl leading-snug">
        {conCuentaExistente
          ? 'Agregue el perfil de personal a su cuenta'
          : dePlataforma
            ? 'Active su cuenta de superadministrador'
            : envio === null
              ? 'Active su cuenta de personal'
              : 'Verifique sus datos y cree su contraseña'}
      </h1>
      <ResumenDeLaInvitacion invitacion={invitacion} />
      {conCuentaExistente ? (
        <ActivacionConCuentaExistente cliente={cliente} token={token} invitacion={invitacion} alInvalidarse={setInvalidaPorAccion} />
      ) : dePlataforma ? (
        <ActivacionDePlataforma cliente={cliente} token={token} alInvalidarse={setInvalidaPorAccion} />
      ) : envio === null ? (
        <PasoDeDatos
          cliente={cliente}
          token={token}
          datosIniciales={datos}
          alEnviar={(personales, enviados) => {
            setDatos(personales)
            setEnvio(enviados)
          }}
          alInvalidarse={setInvalidaPorAccion}
        />
      ) : (
        datos !== null && (
          <PasoDeCodigos
            cliente={cliente}
            token={token}
            datos={datos}
            envio={envio}
            alReenviar={setEnvio}
            alCambiarDatos={() => setEnvio(null)}
            alInvalidarse={setInvalidaPorAccion}
          />
        )
      )}
    </AnchoDePantalla>
  )
}

function InvitacionNoValida({ mensaje }: { mensaje: string }) {
  return (
    <div className="flex flex-col items-center gap-4 py-6 text-center">
      <h1 className="font-titulo text-2xl leading-snug">Esta invitación ya no es válida</h1>
      <p role="alert" className="text-base leading-relaxed text-tinta-suave">
        {mensaje}
      </p>
      <Link to={RUTAS.administrado.portada} className="min-h-11 py-2 text-base text-lacre underline">
        Ir a la portada de la institución
      </Link>
    </div>
  )
}

function ResumenDeLaInvitacion({ invitacion }: { invitacion: Invitacion }) {
  return (
    <section aria-label="Datos de la invitación" className="rounded-tarjeta bg-papel-viejo px-4 py-3 text-base lg:rounded-none lg:bg-transparent lg:p-0">
      <dl className="grid grid-cols-[max-content_minmax(0,1fr)] gap-x-5 gap-y-1.5 lg:grid-cols-[6.875rem_minmax(0,1fr)] lg:gap-y-3">
        <dt className="text-tinta-suave">Institución</dt>
        <dd className="font-semibold">{invitacion.institucion === null ? 'Plataforma Mesa de Partes Virtual' : invitacion.institucion.nombre}</dd>
        <dt className="text-tinta-suave">Rol</dt>
        <dd className="font-semibold">{ROLES[invitacion.rol]}</dd>
        <dt className="text-tinta-suave">Para</dt>
        <dd className="font-semibold">{invitacion.nombres}</dd>
        <dt className="text-tinta-suave">Correo</dt>
        <dd className="font-semibold">{invitacion.correoEnmascarado}</dd>
      </dl>
    </section>
  )
}

/**
 * Pantalla 19 (T126, P049, FR-028, FR-048): activar el perfil de personal con una cuenta que ya existe en la institución. La
 * persona debe tener la sesión activa de esa misma cuenta (contraseña y, si lo tiene, segundo factor): sin ella se le pide
 * iniciar sesión; el token queda guardado solo de forma temporal en `sessionStorage` (`invitacionPendiente.ts`, 30 minutos, T160)
 * y `destinoTrasSesion` la trae de vuelta sola a esta pantalla, sin abrir el enlace otra vez. Con la sesión, `POST /invitaciones/activar` lleva
 * solo el token: no se piden DNI, celular ni códigos y la casilla y los datos de la cuenta no cambian. Si el correo de la
 * invitación no es el de la cuenta, la API responde `invitacion_no_corresponde` y el intento queda en la auditoría.
 */
function ActivacionConCuentaExistente({
  cliente,
  token,
  invitacion,
  alInvalidarse,
}: {
  cliente: typeof clienteDeApi
  token: string
  invitacion: Invitacion
  alInvalidarse: (error: ErrorDeApi) => void
}) {
  const navegar = useNavigate()
  const [sesionVencida, setSesionVencida] = useState(false)
  const sesion = useQuery({
    queryKey: ['sesion', 'invitacion'],
    queryFn: () => resolver(cliente.GET('/auth/sesion')),
    retry: false,
    staleTime: 0,
  })
  const activar = useMutation({
    mutationFn: () => resolver(cliente.POST('/invitaciones/activar', { body: { token } })),
    onSuccess: (nueva) => {
      // La invitación quedó usada: el token guardado se borra antes de elegir el destino (que lo consulta).
      borrarInvitacionPendiente()
      void navegar(destinoTrasSesion(nueva))
    },
    onError: (error) => {
      if (error instanceof ErrorDeApi && error.codigo === 'invitacion_invalida') {
        alInvalidarse(error)
      } else if (error instanceof ErrorDeApi && error.codigo === 'no_autenticado') {
        setSesionVencida(true)
      }
    },
  })

  // T160: sin sesión activa, o con la de otra cuenta, el token queda guardado de forma temporal para volver tras iniciar sesión.
  const noCorresponde = activar.error instanceof ErrorDeApi && activar.error.codigo === 'invitacion_no_corresponde'
  const sinSesionActiva = !sesion.isPending && (sesion.data?.estado !== 'activa' || sesionVencida)
  const debeGuardarElToken = sinSesionActiva || noCorresponde
  useEffect(() => {
    if (debeGuardarElToken) {
      guardarInvitacionPendiente(token)
    }
  }, [debeGuardarElToken, token])

  if (sesion.isPending) {
    return (
      <p role="status" aria-busy="true" className="py-4 text-base">
        Comprobando su sesión…
      </p>
    )
  }

  if (noCorresponde) {
    return (
      <>
        <Aviso tono="error">
          <p>
            Esta invitación no corresponde a la cuenta con la que inició sesión. Cierre sesión e ingrese con la cuenta cuyo correo
            recibió la invitación. El intento queda registrado en la auditoría.
          </p>
        </Aviso>
        <BotonDeCerrarSesion cliente={cliente} anchoCompleto />
      </>
    )
  }

  if (sesion.data?.estado !== 'activa' || sesionVencida) {
    return (
      <>
        <Aviso tono="nota">
          <p>
            Este correo ya tiene una cuenta en la institución. Para activar el perfil de personal, inicie sesión con esa cuenta. Si
            tiene la verificación en dos pasos activa, también le pediremos su código. Al terminar volverá aquí para activar el perfil,
            sin abrir el enlace otra vez.
          </p>
        </Aviso>
        <Boton asChild anchoCompleto>
          <Link to={RUTAS.administrado.ingresar}>Iniciar sesión</Link>
        </Boton>
      </>
    )
  }

  return (
    <>
      <Aviso tono="exito">
        <p>
          Sesión iniciada con la cuenta de {invitacion.correoEnmascarado}. No le pediremos DNI ni celular, y su casilla y sus datos
          no cambian.
        </p>
      </Aviso>
      {activar.error instanceof ErrorDeApi ? <Aviso tono="error">{activar.error.message}</Aviso> : null}
      <p className="text-sm text-tinta-tenue">
        El segundo factor es obligatorio para el personal. Si aún no lo tiene configurado, lo configurará a continuación.
      </p>
      <Boton anchoCompleto cargando={activar.isPending} onClick={() => activar.mutate()}>
        {activar.isPending ? 'Activando el perfil…' : 'Activar perfil de personal'}
      </Boton>
    </>
  )
}

/**
 * Activación de un superadministrador (FR-043): DNI, celular y contraseña, sin códigos de verificación; después debe
 * configurar su segundo factor, obligatorio, antes de acceder a cualquier función.
 */
function ActivacionDePlataforma({ cliente, token, alInvalidarse }: { cliente: typeof clienteDeApi; token: string; alInvalidarse: (error: ErrorDeApi) => void }) {
  const navegar = useNavigate()
  const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(esquemaDePlataforma) })
  const activar = useMutation({
    mutationFn: (valores: z.output<typeof esquemaDePlataforma>) =>
      resolver(
        cliente.POST('/invitaciones/activar', {
          body: { token, dni: valores.dni, celular: valores.celular, contrasena: valores.contrasena },
        }),
      ),
    onSuccess: (sesion) => {
      void navegar(destinoTrasSesion(sesion))
    },
    onError: (error) => {
      if (error instanceof ErrorDeApi && error.codigo === 'invitacion_invalida') {
        alInvalidarse(error)
      }
    },
  })

  return (
    <form noValidate onSubmit={handleSubmit((valores) => activar.mutate(valores))} className="flex flex-col gap-4">
      {activar.error instanceof ErrorDeApi ? <Aviso tono="error">{activar.error.message}</Aviso> : null}
      <CampoDeFormulario
        etiqueta="DNI"
        ayuda="8 dígitos."
        inputMode="numeric"
        autoComplete="off"
        maxLength={8}
        error={formState.errors.dni?.message}
        {...register('dni')}
      />
      <CampoDeFormulario
        etiqueta="Celular"
        ayuda="9 dígitos, empieza con 9."
        inputMode="numeric"
        autoComplete="tel-national"
        maxLength={9}
        error={formState.errors.celular?.message}
        {...register('celular')}
      />
      <CampoDeContrasena
        etiqueta="Cree una contraseña"
        ayuda="Entre 12 y 128 caracteres. Puede usar una frase fácil de recordar."
        autoComplete="new-password"
        error={formState.errors.contrasena?.message}
        {...register('contrasena')}
      />
      <CampoDeContrasena
        etiqueta="Repita la contraseña"
        autoComplete="new-password"
        error={formState.errors.repetir?.message}
        {...register('repetir')}
      />
      <Aviso tono="nota">
        <p>Después deberá configurar la verificación en dos pasos, obligatoria para el superadministrador.</p>
      </Aviso>
      <Boton type="submit" anchoCompleto cargando={activar.isPending}>
        Activar mi cuenta
      </Boton>
    </form>
  )
}

interface PropiedadesDePaso {
  cliente: typeof clienteDeApi
  token: string
  alInvalidarse: (error: ErrorDeApi) => void
}

function PasoDeDatos({
  cliente,
  token,
  datosIniciales,
  alEnviar,
  alInvalidarse,
}: PropiedadesDePaso & { datosIniciales: DatosPersonales | null; alEnviar: (datos: DatosPersonales, envio: CodigosEnviados) => void }) {
  const { register, handleSubmit, formState } = useForm<DatosPersonales>({
    resolver: zodResolver(esquemaDeDatos),
    ...(datosIniciales === null ? {} : { defaultValues: datosIniciales }),
  })
  const enviar = useMutation({
    mutationFn: (datos: DatosPersonales) =>
      resolver(cliente.POST('/invitaciones/codigos', { body: { token, dni: datos.dni, celular: datos.celular } })),
    onSuccess: (envio, datos) => alEnviar(datos, envio),
    onError: (error) => {
      if (error instanceof ErrorDeApi && error.codigo === 'invitacion_invalida') {
        alInvalidarse(error)
      }
    },
  })

  return (
    <form noValidate onSubmit={handleSubmit((datos) => enviar.mutate(datos))} className="flex flex-col gap-4">
      {enviar.error instanceof ErrorDeApi ? (
        <Aviso tono="error">
          <p>
            {enviar.error.codigo === 'dni_ya_registrado'
              ? 'Este DNI ya tiene una cuenta en esta institución. Inicie sesión con ella para activar su invitación o recupere su contraseña.'
              : enviar.error.message}
          </p>
          {enviar.error.codigo === 'dni_ya_registrado' ? (
            <p className="mt-2 flex flex-wrap gap-x-4">
              <Link to={RUTAS.administrado.ingresar} className="min-h-11 py-2 underline">
                Iniciar sesión
              </Link>
              {enlaceDisponible(RUTAS.administrado.olvideContrasena) ? (
                <Link to={RUTAS.administrado.olvideContrasena} className="min-h-11 py-2 underline">
                  Recuperar mi contraseña
                </Link>
              ) : null}
            </p>
          ) : null}
        </Aviso>
      ) : null}
      <div data-fila="datos" className="flex flex-col gap-4 lg:grid lg:grid-cols-2 lg:items-end lg:gap-4">
        <CampoDeFormulario
          etiqueta="DNI"
          ayuda="8 dígitos."
          inputMode="numeric"
          autoComplete="off"
          maxLength={8}
          error={formState.errors.dni?.message}
          {...register('dni')}
        />
        <CampoDeFormulario
          etiqueta="Celular"
          ayuda="9 dígitos, empieza con 9."
          inputMode="numeric"
          autoComplete="tel-national"
          maxLength={9}
          error={formState.errors.celular?.message}
          {...register('celular')}
        />
      </div>
      <p className="text-base leading-relaxed text-tinta-suave">
        Enviaremos un código a su correo y otro por SMS a su celular. Su DNI y su celular solo los conoce la institución.
      </p>
      <div className="flex flex-col lg:flex-row lg:justify-end lg:border-t lg:border-filete lg:pt-5">
        <Boton type="submit" anchoCompleto cargando={enviar.isPending}>
          Enviar códigos de verificación
        </Boton>
      </div>
    </form>
  )
}

function textoDeEspera(segundos: number): string {
  return `Podrá reenviar los códigos en ${segundos} ${segundos === 1 ? 'segundo' : 'segundos'}.`
}

function PasoDeCodigos({
  cliente,
  token,
  datos,
  envio,
  alReenviar,
  alCambiarDatos,
  alInvalidarse,
}: PropiedadesDePaso & {
  datos: DatosPersonales
  envio: CodigosEnviados
  alReenviar: (envio: CodigosEnviados) => void
  alCambiarDatos: () => void
}) {
  const navegar = useNavigate()
  const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(esquemaDeCodigos) })
  const [habilitaEn, setHabilitaEn] = useState(() => Date.now() + envio.reenviarEnSegundos * 1000)
  const [ahora, setAhora] = useState(() => Date.now())

  // La espera mínima entre envíos la fija la API; se cuenta hacia atrás con una marca de tiempo fija.
  useEffect(() => {
    if (habilitaEn <= Date.now()) {
      return undefined
    }
    const reloj = window.setInterval(() => {
      const actual = Date.now()
      setAhora(actual)
      if (actual >= habilitaEn) {
        window.clearInterval(reloj)
      }
    }, 1000)
    return () => window.clearInterval(reloj)
  }, [habilitaEn])

  const restante = Math.max(0, Math.ceil((habilitaEn - ahora) / 1000))
  const alFallar = (error: unknown) => {
    if (error instanceof ErrorDeApi && error.codigo === 'invitacion_invalida') {
      alInvalidarse(error)
    }
  }

  const reenviar = useMutation({
    mutationFn: () => resolver(cliente.POST('/invitaciones/codigos', { body: { token, dni: datos.dni, celular: datos.celular } })),
    onSuccess: (nuevo) => {
      const ahoraMismo = Date.now()
      setAhora(ahoraMismo)
      setHabilitaEn(ahoraMismo + nuevo.reenviarEnSegundos * 1000)
      alReenviar(nuevo)
    },
    onError: alFallar,
  })
  const activar = useMutation({
    mutationFn: (valores: z.output<typeof esquemaDeCodigos>) =>
      resolver(
        cliente.POST('/invitaciones/activar', {
          body: {
            token,
            dni: datos.dni,
            celular: datos.celular,
            contrasena: valores.contrasena,
            codigoCorreo: valores.codigoCorreo,
            codigoCelular: valores.codigoCelular,
          },
        }),
      ),
    onSuccess: (sesion) => {
      void navegar(destinoTrasSesion(sesion))
    },
    onError: alFallar,
  })
  const error = activar.error ?? reenviar.error

  return (
    <form noValidate onSubmit={handleSubmit((valores) => activar.mutate(valores))} className="flex flex-col gap-4">
      <p className="text-base leading-relaxed text-tinta-suave">
        Enviamos un código a {envio.correoEnmascarado} y otro por SMS al {envio.celularEnmascarado}.
      </p>
      {error instanceof ErrorDeApi ? <Aviso tono="error">{error.message}</Aviso> : null}
      <div className="grid grid-cols-2 items-end gap-3">
        <CampoDeFormulario
          etiqueta="Código del correo"
          inputMode="numeric"
          autoComplete="one-time-code"
          maxLength={7}
          error={formState.errors.codigoCorreo?.message}
          className="text-center text-xl tracking-[0.3em]"
          {...register('codigoCorreo')}
        />
        <CampoDeFormulario
          etiqueta="Código del celular"
          inputMode="numeric"
          autoComplete="one-time-code"
          maxLength={7}
          error={formState.errors.codigoCelular?.message}
          className="text-center text-xl tracking-[0.3em]"
          {...register('codigoCelular')}
        />
      </div>
      <div className="flex flex-col items-start gap-1">
        <p className="text-sm text-tinta-tenue">{restante > 0 ? textoDeEspera(restante) : 'Ya puede pedir los códigos de nuevo.'}</p>
        <Boton type="button" variante="secundario" disabled={restante > 0} cargando={reenviar.isPending} onClick={() => reenviar.mutate()}>
          Reenviar códigos
        </Boton>
      </div>
      <CampoDeContrasena
        etiqueta="Cree una contraseña"
        ayuda="Entre 12 y 128 caracteres. Puede usar una frase fácil de recordar."
        autoComplete="new-password"
        error={formState.errors.contrasena?.message}
        {...register('contrasena')}
      />
      <CampoDeContrasena
        etiqueta="Repita la contraseña"
        autoComplete="new-password"
        error={formState.errors.repetir?.message}
        {...register('repetir')}
      />
      <p className="text-center text-sm text-tinta-tenue">
        Después deberá configurar la verificación en dos pasos, obligatoria para el personal.
      </p>
      <Boton type="submit" anchoCompleto cargando={activar.isPending}>
        Activar mi cuenta
      </Boton>
      <button
        type="button"
        onClick={alCambiarDatos}
        className="min-h-11 text-base text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
      >
        Cambiar DNI o celular
      </button>
    </form>
  )
}
