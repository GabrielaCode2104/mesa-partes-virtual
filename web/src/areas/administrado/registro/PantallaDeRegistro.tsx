/*
 * Registro de un administrado en tres pasos (pantallas 1, 2 y 3 de T072, T098; FR-007 a FR-015, FR-037, FR-039). Una sola ruta
 * (`/registro`): 1) sus datos, 2) las tres aceptaciones y la contraseña, y 3) el código del correo. Al terminar el paso 2 se envían
 * los datos y el código (en desarrollo llega al buzón de `/dev/mensajes`); el paso 3 lo verifica y abre la casilla. La contraseña vive
 * solo en el formulario: no se guarda ni sale en la dirección. Enmienda 30 (T473, R-232): un solo código, el del correo, y el celular
 * es de contacto, opcional y sin verificar.
 */
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation, useQuery } from '@tanstack/react-query'
import { ChevronLeft } from 'lucide-react'
import { useEffect, useState } from 'react'
import { useForm } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { z } from 'zod'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import type { components } from '../../../api/esquema'
import { Aviso, Boton, CampoDeContrasena, CampoDeFormulario, Dialogo, Filete } from '../../../componentes'
import { destinoTrasSesion } from '../../../api/sesion'
import { BotonDeCerrarSesion } from '../../comun/acceso/BotonDeCerrarSesion'
import { enlaceDisponible, RUTAS } from '../../../rutas/areas'
import {
  CONTRASENA_LONGITUD_MAXIMA,
  CONTRASENA_LONGITUD_MINIMA,
  MENSAJES_DE_CONTRASENA,
  TEXTO_DE_VIGENCIA_DEL_CODIGO,
} from '../../../reglasDelServidor'

type TextoLegal = components['schemas']['TextoLegal']
type RegistroIniciado = components['schemas']['RegistroIniciado']

const esquemaDeDatos = z.object({
  dni: z.string().regex(/^[0-9]{8}$/, 'El DNI debe tener 8 dígitos.'),
  nombres: z.string().trim().min(3, 'Escriba sus nombres y apellidos (al menos 3 caracteres).').max(150, 'Los nombres pueden tener hasta 150 caracteres.'),
  correo: z.string().trim().pipe(z.email('Escriba un correo electrónico válido.')),
  // Celular de contacto (enmienda 30): opcional; vacío es válido y, si se escribe, debe ser un celular peruano.
  celular: z
    .string()
    .trim()
    .refine((texto) => texto === '' || /^9[0-9]{8}$/.test(texto), 'El celular debe tener 9 dígitos y empezar con 9.'),
})
type DatosPersonales = z.infer<typeof esquemaDeDatos>

/** Los datos para la API: sin celular de contacto no se envía la propiedad. */
function datosParaLaApi({ celular, ...resto }: DatosPersonales) {
  return celular === '' ? resto : { ...resto, celular }
}

const marcada = (mensaje: string) => z.boolean().refine((valor) => valor, mensaje)

const esquemaDeAceptaciones = z
  .object({
    terminos: marcada('Debe aceptar los términos de notificación electrónica para continuar.'),
    datosPersonales: marcada('Debe aceptar el tratamiento de sus datos personales para continuar.'),
    declaracion: marcada('Debe marcar la declaración jurada para continuar.'),
    contrasena: z
      .string()
      .min(CONTRASENA_LONGITUD_MINIMA, MENSAJES_DE_CONTRASENA.corta)
      .max(CONTRASENA_LONGITUD_MAXIMA, MENSAJES_DE_CONTRASENA.larga),
    repetir: z.string(),
  })
  .refine((datos) => datos.contrasena === datos.repetir, { path: ['repetir'], message: 'Las contraseñas no coinciden.' })

const seisDigitos = z
  .string()
  .transform((texto) => texto.replaceAll(' ', ''))
  .pipe(z.string().regex(/^[0-9]{6}$/, 'El código debe tener 6 dígitos.'))
const esquemaDeCodigo = z.object({ codigoCorreo: seisDigitos })

export interface PropiedadesDelRegistro {
  cliente?: typeof clienteDeApi
}

/**
 * Con una sesión abierta no se puede iniciar un registro nuevo (FR-050): se avisa y se ofrece continuar con la sesión (la casilla,
 * o el paso que le falte) o cerrarla para registrarse con otro DNI. Si la sesión no se puede comprobar, se muestra el registro.
 */
export function PantallaDeRegistro({ cliente = clienteDeApi }: PropiedadesDelRegistro) {
  const sesion = useQuery({ queryKey: ['sesion'], queryFn: () => resolver(cliente.GET('/auth/sesion')), retry: false })

  if (sesion.isPending) {
    return (
      <p role="status" aria-busy="true" className="py-8 text-center text-base">
        Comprobando su sesión…
      </p>
    )
  }
  // Una respuesta sin roles no es una sesión (defensa ante un proxy o una página de error que respondió 200).
  if (sesion.data !== undefined && Array.isArray(sesion.data.roles)) {
    const destino = destinoTrasSesion(sesion.data)
    return (
      <div className="flex flex-col gap-4">
        <h1 className="font-titulo text-xl leading-snug">Ya tiene una sesión abierta</h1>
        <Aviso tono="nota">
          Para abrir una casilla nueva primero debe cerrar la sesión actual. Si lo que quiere es usar su casilla, continúe con su sesión.
        </Aviso>
        <Boton asChild anchoCompleto>
          <Link to={destino}>{destino === RUTAS.administrado.casilla ? 'Ir a mi casilla' : 'Continuar con mi sesión'}</Link>
        </Boton>
        <BotonDeCerrarSesion cliente={cliente} anchoCompleto />
      </div>
    )
  }
  return <FormularioDeRegistro cliente={cliente} />
}

function FormularioDeRegistro({ cliente }: { cliente: typeof clienteDeApi }) {
  // Los datos del paso 1 se conservan al volver: la persona no los vuelve a escribir.
  const [datos, setDatos] = useState<DatosPersonales | null>(null)
  const [paso, setPaso] = useState<1 | 2 | 3>(1)
  const [inicio, setInicio] = useState<RegistroIniciado | null>(null)

  if (paso === 1 || datos === null) {
    return (
      <PasoDeDatos
        cliente={cliente}
        datosIniciales={datos}
        alContinuar={(escritos) => {
          setDatos(escritos)
          setPaso(2)
        }}
      />
    )
  }
  if (paso === 2 || inicio === null) {
    return (
      <PasoDeAceptaciones
        cliente={cliente}
        datos={datos}
        alVolver={() => setPaso(1)}
        alEnviar={(iniciado) => {
          setInicio(iniciado)
          setPaso(3)
        }}
      />
    )
  }
  return <PasoDeVerificacion cliente={cliente} inicio={inicio} alVolver={() => setPaso(2)} />
}

function Progreso({ paso, titulo }: { paso: 1 | 2 | 3; titulo: string }) {
  return (
    <div>
      <p className="text-xs font-semibold tracking-[0.15em] text-tinta-tenue">{`PASO ${paso} DE 3 · ${titulo}`}</p>
      <div aria-hidden="true" className="mt-2 flex gap-1.5">
        {[1, 2, 3].map((n) => (
          <div key={n} className={`h-1 flex-1 rounded-sm ${n <= paso ? 'bg-lacre' : 'bg-papel-viejo'}`} />
        ))}
      </div>
    </div>
  )
}

function BotonDeVolver({ alVolver }: { alVolver: () => void }) {
  return (
    <button
      type="button"
      onClick={alVolver}
      aria-label="Volver al paso anterior"
      className="-ml-2 flex size-11 items-center justify-center text-tinta-sepia focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
    >
      <ChevronLeft aria-hidden="true" className="size-6" />
    </button>
  )
}

// ---------- paso 1: sus datos (pantalla 1) ----------

/**
 * Aviso de un error del registro. Un DNI que ya tiene casilla explica qué hacer y ofrece las dos salidas: iniciar sesión y recuperar la
 * contraseña (FR-049). Mientras no exista la pantalla de recuperar la contraseña (T115) se nombra la salida sin enlace.
 */
function AvisoDeRegistro({ error }: { error: ErrorDeApi }) {
  return (
    <Aviso tono="error">
      <p>{error.message}</p>
      {error.codigo === 'dni_ya_registrado' ? (
        <p className="mt-2 flex flex-wrap gap-x-4">
          <Link to={RUTAS.administrado.ingresar} className="min-h-11 py-2 underline">
            Iniciar sesión
          </Link>
          {enlaceDisponible(RUTAS.administrado.olvideContrasena) ? (
            <Link to={RUTAS.administrado.olvideContrasena} className="min-h-11 py-2 underline">
              Olvidé mi contraseña
            </Link>
          ) : (
            <span className="min-h-11 py-2">Olvidé mi contraseña. Esta opción estará disponible pronto.</span>
          )}
        </p>
      ) : null}
    </Aviso>
  )
}

function PasoDeDatos({
  cliente,
  datosIniciales,
  alContinuar,
}: {
  cliente: typeof clienteDeApi
  datosIniciales: DatosPersonales | null
  alContinuar: (datos: DatosPersonales) => void
}) {
  const { register, handleSubmit, formState } = useForm<DatosPersonales>({
    resolver: zodResolver(esquemaDeDatos),
    ...(datosIniciales === null ? {} : { defaultValues: datosIniciales }),
  })
  // Al presionar «Continuar» se comprueban el DNI y el correo, antes de pedir aceptaciones y contraseña (FR-049).
  const validar = useMutation({
    mutationFn: (valores: DatosPersonales) => resolver(cliente.POST('/registro/validar-datos', { body: datosParaLaApi(valores) })),
    onSuccess: (_respuesta, valores) => alContinuar(valores),
  })

  return (
    <form noValidate onSubmit={handleSubmit((valores) => validar.mutate(valores))} className="flex flex-col gap-4">
      <Progreso paso={1} titulo="SUS DATOS" />
      <h1 className="font-titulo text-2xl leading-snug">Abra su casilla electrónica</h1>
      <p className="text-base leading-relaxed text-tinta-suave">
        Con su casilla podrá presentar trámites y recibir las respuestas de la institución sin acudir en persona.
      </p>
      {validar.error instanceof ErrorDeApi ? <AvisoDeRegistro error={validar.error} /> : null}
      <CampoDeFormulario etiqueta="DNI" inputMode="numeric" autoComplete="username" maxLength={8} error={formState.errors.dni?.message} {...register('dni')} />
      <CampoDeFormulario etiqueta="Nombres y apellidos" autoComplete="name" error={formState.errors.nombres?.message} {...register('nombres')} />
      <CampoDeFormulario etiqueta="Correo electrónico" type="email" autoComplete="email" error={formState.errors.correo?.message} {...register('correo')} />
      <CampoDeFormulario
        etiqueta="Celular de contacto (opcional)"
        ayuda="La institución podrá usarlo para comunicarse sobre su trámite."
        inputMode="numeric"
        autoComplete="tel-national"
        maxLength={9}
        error={formState.errors.celular?.message}
        {...register('celular')}
      />
      <Boton type="submit" anchoCompleto cargando={validar.isPending}>
        Continuar
      </Boton>
      <p className="text-center">
        <Link to={RUTAS.administrado.ingresar} className="min-h-11 py-2 text-base text-lacre underline">
          Ya tengo cuenta · Iniciar sesión
        </Link>
      </p>
    </form>
  )
}

// ---------- paso 2: aceptaciones y contraseña (pantalla 2) ----------

type Valores = z.input<typeof esquemaDeAceptaciones>

function PasoDeAceptaciones({
  cliente,
  datos,
  alVolver,
  alEnviar,
}: {
  cliente: typeof clienteDeApi
  datos: DatosPersonales
  alVolver: () => void
  alEnviar: (inicio: RegistroIniciado) => void
}) {
  const [leyendo, setLeyendo] = useState<TextoLegal | null>(null)
  const textos = useQuery({
    queryKey: ['textos-legales'],
    queryFn: () => resolver(cliente.GET('/textos-legales')),
    staleTime: 5 * 60_000,
  })
  const { register, handleSubmit, formState } = useForm<Valores>({
    resolver: zodResolver(esquemaDeAceptaciones),
    defaultValues: { terminos: false, datosPersonales: false, declaracion: false },
  })
  const iniciar = useMutation({
    mutationFn: (valores: z.output<typeof esquemaDeAceptaciones>) => {
      const idDe = (tipo: TextoLegal['tipo']) => textos.data?.find((t) => t.tipo === tipo)?.id ?? ''
      return resolver(
        cliente.POST('/registro', {
          body: {
            ...datosParaLaApi(datos),
            contrasena: valores.contrasena,
            aceptaciones: {
              terminosNotificacionId: idDe('terminos_notificacion'),
              datosPersonalesId: idDe('datos_personales'),
              declaracionJuradaId: idDe('declaracion_jurada'),
            },
          },
        }),
      )
    },
    onSuccess: alEnviar,
  })
  const textoDe = (tipo: TextoLegal['tipo']) => textos.data?.find((t) => t.tipo === tipo) ?? null

  return (
    <form noValidate onSubmit={handleSubmit((valores) => iniciar.mutate(valores))} className="flex flex-col gap-4">
      <BotonDeVolver alVolver={alVolver} />
      <Progreso paso={2} titulo="ACEPTACIONES" />
      <h1 className="font-titulo text-xl leading-snug">Lea y acepte antes de continuar</h1>
      {textos.isError ? (
        <Aviso tono="error">
          <p>No pudimos cargar los textos que debe aceptar. Revise su conexión y pulse «Reintentar».</p>
          <Boton type="button" variante="secundario" className="mt-2" onClick={() => void textos.refetch()}>
            Reintentar
          </Boton>
        </Aviso>
      ) : null}
      {iniciar.error instanceof ErrorDeApi ? <AvisoDeRegistro error={iniciar.error} /> : null}
      <div className="flex flex-col gap-3.5 rounded-tarjeta bg-papel-viejo p-3.5">
        <Aceptacion
          registro={register('terminos')}
          error={formState.errors.terminos?.message}
          enlace={{ etiqueta: 'Leer términos', alPulsar: () => setLeyendo(textoDe('terminos_notificacion')) }}
        >
          Acepto recibir notificaciones en mi casilla electrónica, con alertas a mi correo, conforme a la Ley 31736.
        </Aceptacion>
        <Aceptacion
          registro={register('datosPersonales')}
          error={formState.errors.datosPersonales?.message}
          enlace={{ etiqueta: 'Leer política', alPulsar: () => setLeyendo(textoDe('datos_personales')) }}
        >
          Autorizo el tratamiento de mis datos personales conforme a la Ley 29733.
        </Aceptacion>
        <Aceptacion
          registro={register('declaracion')}
          error={formState.errors.declaracion?.message}
          enlace={{ etiqueta: 'Leer declaración', alPulsar: () => setLeyendo(textoDe('declaracion_jurada')) }}
        >
          Declaro bajo juramento que mis datos son verídicos y que soy mayor de edad.
        </Aceptacion>
      </div>
      <CampoDeContrasena
        etiqueta="Cree una contraseña"
        ayuda={`${MENSAJES_DE_CONTRASENA.minimo} Puede usar una frase fácil de recordar.`}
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
      <p className="text-base text-tinta-suave">Enviaremos un código a su correo.</p>
      <Boton type="submit" anchoCompleto cargando={iniciar.isPending} disabled={textos.data === undefined}>
        Enviar código de verificación
      </Boton>
      {leyendo !== null ? (
        <Dialogo titulo={leyendo.titulo} alCerrar={() => setLeyendo(null)}>
          <div className="flex flex-col gap-4">
            <p className="whitespace-pre-line text-base leading-relaxed">{leyendo.contenido}</p>
            <div className="flex justify-end">
              <Boton onClick={() => setLeyendo(null)}>Cerrar</Boton>
            </div>
          </div>
        </Dialogo>
      ) : null}
    </form>
  )
}

function Aceptacion({
  registro,
  error,
  enlace,
  children,
}: {
  registro: ReturnType<ReturnType<typeof useForm<Valores>>['register']>
  error: string | undefined
  enlace: { etiqueta: string; alPulsar: () => void }
  children: string
}) {
  return (
    <div className="flex flex-col gap-1">
      <label className="flex items-start gap-3 text-base leading-relaxed">
        <input
          type="checkbox"
          aria-invalid={error ? true : undefined}
          className="mt-0.5 size-6 shrink-0 accent-lacre focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
          {...registro}
        />
        <span>{children}</span>
      </label>
      <button
        type="button"
        onClick={enlace.alPulsar}
        className="ml-9 min-h-11 self-start text-base text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
      >
        {enlace.etiqueta}
      </button>
      {error ? (
        <p role="alert" className="ml-9 text-sm font-semibold text-lacre">
          {error}
        </p>
      ) : null}
    </div>
  )
}

// ---------- paso 3: verificación (pantalla 3) ----------

function textoDeEspera(segundos: number): string {
  return `Podrá reenviar el código en ${segundos} ${segundos === 1 ? 'segundo' : 'segundos'}.`
}

function PasoDeVerificacion({
  cliente,
  inicio,
  alVolver,
}: {
  cliente: typeof clienteDeApi
  inicio: RegistroIniciado
  alVolver: () => void
}) {
  const navegar = useNavigate()
  const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(esquemaDeCodigo) })
  const [habilitaEn, setHabilitaEn] = useState(() => Date.now() + inicio.reenviarEnSegundos * 1000)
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

  const verificar = useMutation({
    mutationFn: (valores: z.output<typeof esquemaDeCodigo>) =>
      resolver(
        cliente.POST('/registro/{registroId}/verificar', {
          params: { path: { registroId: inicio.registroId } },
          body: { codigoCorreo: valores.codigoCorreo },
        }),
      ),
    onSuccess: () => {
      void navegar(RUTAS.administrado.casilla)
    },
  })
  const reenviar = useMutation({
    mutationFn: () =>
      resolver(
        cliente.POST('/registro/{registroId}/reenviar', { params: { path: { registroId: inicio.registroId } }, body: { canal: 'correo' } }),
      ),
    onSuccess: (nuevo) => {
      const ahoraMismo = Date.now()
      setAhora(ahoraMismo)
      setHabilitaEn(ahoraMismo + nuevo.reenviarEnSegundos * 1000)
    },
  })
  const error = verificar.error ?? reenviar.error

  return (
    <form noValidate onSubmit={handleSubmit((valores) => verificar.mutate(valores))} className="flex flex-col gap-4">
      <BotonDeVolver alVolver={alVolver} />
      <Progreso paso={3} titulo="VERIFICACIÓN" />
      <h1 className="font-titulo text-xl leading-snug">Confirme que el correo es suyo</h1>
      <p className="text-base leading-relaxed text-tinta-suave">
        {`Le enviamos un código de 6 dígitos a ${inicio.correoEnmascarado}. ${TEXTO_DE_VIGENCIA_DEL_CODIGO}`}
      </p>
      {error instanceof ErrorDeApi ? <Aviso tono="error">{error.message}</Aviso> : null}
      <CampoDeFormulario
        etiqueta="Código del correo"
        inputMode="numeric"
        autoComplete="one-time-code"
        maxLength={7}
        error={formState.errors.codigoCorreo?.message}
        className="text-center text-2xl tracking-[0.3em]"
        {...register('codigoCorreo')}
      />
      <div className="flex flex-col items-start gap-2">
        <p className="text-base text-tinta-suave">¿No le llegó?</p>
        <p className="text-sm text-tinta-tenue">{restante > 0 ? textoDeEspera(restante) : 'Ya puede pedir el código de nuevo.'}</p>
        <Boton type="button" variante="secundario" disabled={restante > 0} cargando={reenviar.isPending} onClick={() => reenviar.mutate()}>
          Reenviar el código
        </Boton>
      </div>
      <Filete />
      <Boton type="submit" anchoCompleto cargando={verificar.isPending}>
        Verificar y abrir mi casilla
      </Boton>
    </form>
  )
}
