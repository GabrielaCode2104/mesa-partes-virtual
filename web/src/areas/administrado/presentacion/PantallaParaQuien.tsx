/*
 * Pantalla 60, paso 2 de 4 de la presentación: «¿Para quién es el trámite?» (T255, FR-268, FR-269, RNF-16). «Para mí» pide la
 * situación propia (estudiante con su grado o exalumno con su año de egreso); «Para un estudiante que represento» pide sus nombres,
 * su DNI, su situación y la relación (padre, madre o apoderado). Un error deja a la persona en el formulario con lo que escribió. El
 * error de un campo, sea que lo detecte la interfaz o lo devuelva la API en `errores[].campo`, se muestra junto a ese campo y el foco
 * pasa a él (T374, RNF-29 c). Los demás errores van en el aviso general con el foco en el mensaje. Al continuar se crea el borrador
 * y se pasa a adjuntar.
 */
import { useMutation } from '@tanstack/react-query'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { useNavigate } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import type { CrearBorrador } from '../../../api/presentacion'
import { Aviso, Boton, CampoDeFormulario, cn } from '../../../componentes'
import { useTramitePublico } from '../../../api/tramites'
import { RUTAS, rutaDeDocumentos, rutaDelTramite } from '../../../rutas/areas'
import { AsistenteDePresentacion, CabeceraDelPaso, PieDelPaso, useNombreDelSolicitante } from './comunes'

type ParaQuien = 'propio' | 'representacion'
type Situacion = 'estudiante' | 'exalumno'
type Relacion = 'padre' | 'madre' | 'apoderado'

/** Campos del formulario que pueden tener su propio error. */
type Campo = 'nombres' | 'dni' | 'relacion' | 'grado' | 'anioEgreso'

const MENSAJES_DE_CAMPO: Readonly<Record<Campo, string>> = {
  nombres: 'Escriba los nombres y apellidos del estudiante.',
  dni: 'El DNI del estudiante tiene 8 dígitos. Revíselo y vuelva a intentarlo.',
  relacion: 'Elija su relación con el estudiante. Puede ser padre, madre o apoderado.',
  grado: 'Escriba el grado que cursa.',
  anioEgreso: 'Escriba el año de egreso con cuatro cifras (por ejemplo, 2019).',
}

/** Último tramo del nombre de campo de la API en minúsculas (`beneficiario.dni`, `condicionPropia.anioEgreso`) y el campo de la pantalla. */
const CAMPO_POR_NOMBRE_DE_LA_API: Readonly<Record<string, Campo>> = {
  nombres: 'nombres',
  dni: 'dni',
  relacion: 'relacion',
  grado: 'grado',
  anioegreso: 'anioEgreso',
}

/** El campo de la pantalla al que pertenece un error de la API, si lo hay. */
function campoDelError(fallo: ErrorDeApi): Campo | undefined {
  if (fallo.codigo === 'dni_igual_al_solicitante') {
    return 'dni'
  }
  for (const error of fallo.errores) {
    const nombre = error.campo?.split('.').pop()?.toLowerCase()
    const campo = nombre === undefined ? undefined : CAMPO_POR_NOMBRE_DE_LA_API[nombre]
    if (campo !== undefined) {
      return campo
    }
  }
  return undefined
}

export interface PropiedadesParaQuien {
  cliente?: typeof clienteDeApi
  tramiteId: string
}

// T415 (RNF-31): desde 1024 px las opciones se ven como botones segmentados en fila (el radio queda para los lectores de pantalla).
const RELACIONES: Readonly<Record<Relacion, string>> = { padre: 'Padre', madre: 'Madre', apoderado: 'Apoderado' }

const ESTILO_DE_OPCION =
  'flex min-h-11 items-center gap-3 rounded-control border-2 border-borde-campo bg-papel-claro px-3 py-2 text-base has-[:checked]:border-tinta-sepia ' +
  'lg:min-h-[2.875rem] lg:justify-center lg:border lg:border-borde-campo lg:bg-transparent lg:px-[1.125rem] lg:font-semibold lg:cursor-pointer ' +
  'lg:has-[:checked]:border-lacre lg:has-[:checked]:bg-lacre lg:has-[:checked]:text-papel-claro ' +
  'has-[:focus-visible]:outline-2 has-[:focus-visible]:outline-offset-2 has-[:focus-visible]:outline-tinta-sepia'

function Opcion({ nombre, valor, elegido, alElegir, children }: { nombre: string; valor: string; elegido: boolean; alElegir: () => void; children: string }) {
  return (
    <label className={ESTILO_DE_OPCION}>
      <input type="radio" name={nombre} value={valor} checked={elegido} onChange={alElegir} className="size-5 accent-tinta-sepia lg:sr-only" />
      {children}
    </label>
  )
}

export function PantallaParaQuien({ cliente = clienteDeApi, tramiteId }: PropiedadesParaQuien) {
  const navegar = useNavigate()
  const [paraQuien, setParaQuien] = useState<ParaQuien | undefined>()
  const [situacion, setSituacion] = useState<Situacion | undefined>()
  const [grado, setGrado] = useState('')
  const [anioEgreso, setAnioEgreso] = useState('')
  const [nombres, setNombres] = useState('')
  const [dni, setDni] = useState('')
  const [relacion, setRelacion] = useState<Relacion | ''>('')
  const [error, setError] = useState<{ mensaje: string; vez: number } | undefined>()
  const [errorDeCampo, setErrorDeCampo] = useState<{ campo: Campo; mensaje: string; vez: number } | undefined>()
  const campos = useRef<Partial<Record<Campo, HTMLElement | null>>>({})

  // El foco pasa al campo con error cada vez que aparece uno nuevo, también si es el mismo campo otra vez.
  useEffect(() => {
    if (errorDeCampo === undefined) {
      return
    }
    const elemento = campos.current[errorDeCampo.campo]
    elemento?.scrollIntoView?.({ block: 'center' })
    elemento?.focus({ preventScroll: true })
  }, [errorDeCampo])

  const crear = useMutation({
    mutationFn: (cuerpo: CrearBorrador) => resolver(cliente.POST('/presentaciones/borradores', { body: cuerpo })),
    onSuccess: (borrador) => void navegar(rutaDeDocumentos(borrador.id)),
    onError: (fallo) => {
      if (fallo instanceof ErrorDeApi && fallo.codigo === 'no_autenticado') {
        void navegar(RUTAS.administrado.ingresar) // sin sesión: primero inicia sesión
        return
      }
      if (fallo instanceof ErrorDeApi) {
        const campo = campoDelError(fallo)
        if (campo !== undefined) {
          // El mensaje del servidor solo se usa si dice algo de ese campo; si no, el de la pantalla.
          mostrarErrorDeCampo(campo, fallo.codigo === 'dni_igual_al_solicitante' ? fallo.message : MENSAJES_DE_CAMPO[campo])
          return
        }
      }
      mostrarError(fallo instanceof ErrorDeApi ? fallo.message : mensajeParaCodigo(undefined))
    },
  })

  function mostrarError(mensaje: string) {
    setErrorDeCampo(undefined)
    setError((anterior) => ({ mensaje, vez: (anterior?.vez ?? 0) + 1 }))
  }

  function mostrarErrorDeCampo(campo: Campo, mensaje: string) {
    setError(undefined)
    setErrorDeCampo((anterior) => ({ campo, mensaje, vez: (anterior?.vez ?? 0) + 1 }))
  }

  /** Quita el error de un campo cuando la persona lo corrige. */
  function corregir(campo: Campo) {
    setErrorDeCampo((anterior) => (anterior?.campo === campo ? undefined : anterior))
  }

  /** Valida en el navegador lo mismo que la API, para no hacer esperar a la persona; la API vuelve a validarlo todo. */
  function validar(): { campo?: Campo; mensaje: string } | undefined {
    if (paraQuien === undefined) {
      return { mensaje: 'Elija para quién es el trámite. Puede ser para usted o para un estudiante que representa.' }
    }
    if (paraQuien === 'representacion') {
      if (nombres.trim().length < 3) {
        return { campo: 'nombres', mensaje: MENSAJES_DE_CAMPO.nombres }
      }
      if (!/^\d{8}$/.test(dni)) {
        return { campo: 'dni', mensaje: MENSAJES_DE_CAMPO.dni }
      }
      if (relacion === '') {
        return { campo: 'relacion', mensaje: MENSAJES_DE_CAMPO.relacion }
      }
    }
    if (situacion === undefined) {
      return { mensaje: 'Elija si es estudiante o exalumno.' }
    }
    if (situacion === 'estudiante' && grado.trim() === '') {
      return { campo: 'grado', mensaje: MENSAJES_DE_CAMPO.grado }
    }
    const anio = Number(anioEgreso)
    if (situacion === 'exalumno' && (!Number.isInteger(anio) || anio < 1950 || anio > new Date().getFullYear())) {
      return { campo: 'anioEgreso', mensaje: MENSAJES_DE_CAMPO.anioEgreso }
    }
    return undefined
  }

  function alEnviar(evento: FormEvent) {
    evento.preventDefault()
    const problema = validar()
    if (problema !== undefined) {
      if (problema.campo === undefined) {
        mostrarError(problema.mensaje)
      } else {
        mostrarErrorDeCampo(problema.campo, problema.mensaje)
      }
      return
    }
    setError(undefined)
    setErrorDeCampo(undefined)
    const condicion =
      situacion === 'estudiante' ? { situacion: 'estudiante' as const, grado: grado.trim() } : { situacion: 'exalumno' as const, anioEgreso: Number(anioEgreso) }
    crear.mutate(
      paraQuien === 'propio'
        ? { tramiteId, paraQuien: 'propio', condicionPropia: condicion }
        : { tramiteId, paraQuien: 'representacion', beneficiario: { nombres: nombres.trim(), dni, ...condicion }, relacion: relacion as Relacion },
    )
  }

  /** El error del campo, o nada si el error vigente es de otro campo. */
  function mensajeDe(campo: Campo): string | undefined {
    return errorDeCampo?.campo === campo ? errorDeCampo.mensaje : undefined
  }

  const esPropio = paraQuien === 'propio'
  const tramite = useTramitePublico(tramiteId, cliente).data
  const solicitante = useNombreDelSolicitante(cliente)
  return (
    <AsistenteDePresentacion paso={2} tramiteId={tramiteId} tramite={tramite === undefined ? undefined : { nombre: tramite.nombre }}>
    <form noValidate onSubmit={alEnviar} className="flex flex-col gap-4 lg:gap-5">
      <CabeceraDelPaso
        paso={2}
        titulo="¿Para quién es el trámite?"
        descripcion="Usted presenta el trámite desde su casilla. Puede ser para usted o para un estudiante que representa."
        tramite={tramite === undefined ? undefined : { nombre: tramite.nombre, costo: tramite.costo }}
      />
      {solicitante === undefined ? null : (
        <p className="text-[0.9375rem] leading-normal text-tinta-suave">
          Solicitante <strong className="text-tinta-sepia">{solicitante}</strong>, dueña o dueño de esta casilla. No le pedimos copia de su DNI.
        </p>
      )}
      {error === undefined ? null : (
        <Aviso key={error.vez} tono="error">
          {error.mensaje}
        </Aviso>
      )}
      <fieldset className="flex flex-col gap-2">
        <legend className="mb-1 text-base font-semibold">El trámite es</legend>
        <div className="flex flex-col gap-2 lg:flex-row lg:gap-2.5">
          <Opcion nombre="para-quien" valor="propio" elegido={esPropio} alElegir={() => setParaQuien('propio')}>
            Para mí
          </Opcion>
          <Opcion nombre="para-quien" valor="representacion" elegido={paraQuien === 'representacion'} alElegir={() => setParaQuien('representacion')}>
            Para un estudiante que represento
          </Opcion>
        </div>
      </fieldset>

      {paraQuien === 'representacion' ? (
        <>
          <CampoDeFormulario
            etiqueta="Nombres y apellidos del estudiante"
            autoComplete="off"
            value={nombres}
            error={mensajeDe('nombres')}
            ref={(elemento) => {
              campos.current.nombres = elemento
            }}
            onChange={(e) => {
              setNombres(e.target.value)
              corregir('nombres')
            }}
          />
          <CampoDeFormulario
            etiqueta="DNI del estudiante"
            ayuda="8 dígitos. Se escribe como dato y no se pide copia del DNI."
            inputMode="numeric"
            maxLength={8}
            autoComplete="off"
            value={dni}
            error={mensajeDe('dni')}
            ref={(elemento) => {
              campos.current.dni = elemento
            }}
            onChange={(e) => {
              setDni(e.target.value.replace(/\D/g, ''))
              corregir('dni')
            }}
          />
          <div className="flex flex-col gap-1.5">
            <p id="relacion-etiqueta" className="text-base font-semibold text-tinta-sepia">
              Su relación con el estudiante
            </p>
            {/* T424: tres opciones segmentadas que siguen siendo radios; el grupo recibe el foco y el error, como cualquier campo (T374). */}
            <div
              role="radiogroup"
              aria-labelledby="relacion-etiqueta"
              tabIndex={-1}
              ref={(elemento) => {
                campos.current.relacion = elemento
              }}
              aria-invalid={mensajeDe('relacion') === undefined ? undefined : true}
              aria-describedby={mensajeDe('relacion') === undefined ? undefined : 'relacion-error'}
              className={cn('flex flex-col gap-2 rounded-control outline-offset-4 lg:flex-row lg:gap-2.5', mensajeDe('relacion') !== undefined && 'outline-2 outline-lacre')}
            >
              {(['padre', 'madre', 'apoderado'] as const).map((valor) => (
                <Opcion
                  key={valor}
                  nombre="relacion"
                  valor={valor}
                  elegido={relacion === valor}
                  alElegir={() => {
                    setRelacion(valor)
                    corregir('relacion')
                  }}
                >
                  {RELACIONES[valor]}
                </Opcion>
              ))}
            </div>
            {mensajeDe('relacion') === undefined ? null : (
              <p id="relacion-error" role="alert" className="text-sm font-semibold text-lacre">
                {mensajeDe('relacion')}
              </p>
            )}
            {relacion === 'apoderado' ? <p className="text-sm text-tinta-tenue">Como apoderado deberá adjuntar una carta poder simple en el siguiente paso.</p> : null}
          </div>
        </>
      ) : null}

      {paraQuien === undefined ? null : (
        <fieldset className="flex flex-col gap-2">
          <legend className="mb-1 text-base font-semibold">{esPropio ? 'Usted es' : 'El estudiante es'}</legend>
          <div className="flex flex-col gap-2 lg:flex-row lg:gap-2.5">
            <Opcion nombre="situacion" valor="estudiante" elegido={situacion === 'estudiante'} alElegir={() => setSituacion('estudiante')}>
              Estudiante
            </Opcion>
            <Opcion nombre="situacion" valor="exalumno" elegido={situacion === 'exalumno'} alElegir={() => setSituacion('exalumno')}>
              Exalumno
            </Opcion>
          </div>
          {situacion === 'estudiante' ? (
            <CampoDeFormulario
              etiqueta="Grado"
              ayuda="Por ejemplo, 3.º de secundaria."
              value={grado}
              error={mensajeDe('grado')}
              ref={(elemento) => {
                campos.current.grado = elemento
              }}
              onChange={(e) => {
                setGrado(e.target.value)
                corregir('grado')
              }}
            />
          ) : null}
          {situacion === 'exalumno' ? (
            <CampoDeFormulario
              etiqueta="Año de egreso"
              inputMode="numeric"
              maxLength={4}
              value={anioEgreso}
              error={mensajeDe('anioEgreso')}
              ref={(elemento) => {
                campos.current.anioEgreso = elemento
              }}
              onChange={(e) => {
                setAnioEgreso(e.target.value.replace(/\D/g, ''))
                corregir('anioEgreso')
              }}
            />
          ) : null}
        </fieldset>
      )}

      <PieDelPaso volverA={rutaDelTramite(tramiteId)}>
        <Boton type="submit" cargando={crear.isPending} anchoCompleto>
          {crear.isPending ? 'Guardando…' : 'Continuar'}
        </Boton>
      </PieDelPaso>
    </form>
    </AsistenteDePresentacion>
  )
}
