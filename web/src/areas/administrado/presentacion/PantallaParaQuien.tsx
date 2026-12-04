/*
 * Pantalla 60, paso 2 de 4 de la presentación: «¿Para quién es el trámite?» (T255, FR-268, FR-269, RNF-16). «Para mí» pide la
 * situación propia (estudiante con su grado o exalumno con su año de egreso); «Para un estudiante que represento» pide sus nombres,
 * su DNI, su situación y la relación (padre, madre o apoderado). Un error deja a la persona en el formulario con lo que escribió y
 * mueve el foco al mensaje. Al continuar se crea el borrador y se pasa a adjuntar.
 */
import { useMutation } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useNavigate } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import type { CrearBorrador } from '../../../api/presentacion'
import { Aviso, Boton, CampoDeFormulario } from '../../../componentes'
import { RUTAS, rutaDeDocumentos } from '../../../rutas/areas'
import { CabeceraDelPaso } from './comunes'

type ParaQuien = 'propio' | 'representacion'
type Situacion = 'estudiante' | 'exalumno'
type Relacion = 'padre' | 'madre' | 'apoderado'

export interface PropiedadesParaQuien {
  cliente?: typeof clienteDeApi
  tramiteId: string
}

const ESTILO_DE_OPCION =
  'flex min-h-11 items-center gap-3 rounded-control border-2 border-borde-campo bg-papel-claro px-3 py-2 text-base has-[:checked]:border-tinta-sepia'

function Opcion({ nombre, valor, elegido, alElegir, children }: { nombre: string; valor: string; elegido: boolean; alElegir: () => void; children: string }) {
  return (
    <label className={ESTILO_DE_OPCION}>
      <input type="radio" name={nombre} value={valor} checked={elegido} onChange={alElegir} className="size-5 accent-tinta-sepia" />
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

  const crear = useMutation({
    mutationFn: (cuerpo: CrearBorrador) => resolver(cliente.POST('/presentaciones/borradores', { body: cuerpo })),
    onSuccess: (borrador) => void navegar(rutaDeDocumentos(borrador.id)),
    onError: (fallo) => {
      if (fallo instanceof ErrorDeApi && fallo.codigo === 'no_autenticado') {
        void navegar(RUTAS.administrado.ingresar) // sin sesión: primero inicia sesión
        return
      }
      mostrarError(fallo instanceof ErrorDeApi ? fallo.message : mensajeParaCodigo(undefined))
    },
  })

  function mostrarError(mensaje: string) {
    setError((anterior) => ({ mensaje, vez: (anterior?.vez ?? 0) + 1 }))
  }

  /** Valida en el navegador lo mismo que la API, para no hacer esperar a la persona; la API vuelve a validarlo todo. */
  function validar(): string | undefined {
    if (paraQuien === undefined) {
      return 'Elija para quién es el trámite. Puede ser para usted o para un estudiante que representa.'
    }
    if (paraQuien === 'representacion') {
      if (nombres.trim().length < 3) {
        return 'Escriba los nombres y apellidos del estudiante.'
      }
      if (!/^\d{8}$/.test(dni)) {
        return 'El DNI del estudiante tiene 8 dígitos. Revíselo y vuelva a intentarlo.'
      }
      if (relacion === '') {
        return 'Elija su relación con el estudiante. Puede ser padre, madre o apoderado.'
      }
    }
    if (situacion === undefined) {
      return 'Elija si es estudiante o exalumno.'
    }
    if (situacion === 'estudiante' && grado.trim() === '') {
      return 'Escriba el grado que cursa.'
    }
    const anio = Number(anioEgreso)
    if (situacion === 'exalumno' && (!Number.isInteger(anio) || anio < 1950 || anio > new Date().getFullYear())) {
      return 'Escriba el año de egreso con cuatro cifras (por ejemplo, 2019).'
    }
    return undefined
  }

  function alEnviar(evento: FormEvent) {
    evento.preventDefault()
    const problema = validar()
    if (problema !== undefined) {
      mostrarError(problema)
      return
    }
    const condicion =
      situacion === 'estudiante' ? { situacion: 'estudiante' as const, grado: grado.trim() } : { situacion: 'exalumno' as const, anioEgreso: Number(anioEgreso) }
    crear.mutate(
      paraQuien === 'propio'
        ? { tramiteId, paraQuien: 'propio', condicionPropia: condicion }
        : { tramiteId, paraQuien: 'representacion', beneficiario: { nombres: nombres.trim(), dni, ...condicion }, relacion: relacion as Relacion },
    )
  }

  const esPropio = paraQuien === 'propio'
  return (
    <form noValidate onSubmit={alEnviar} className="flex flex-col gap-4 py-4">
      <CabeceraDelPaso
        paso={2}
        titulo="¿Para quién es el trámite?"
        descripcion="Usted presenta el trámite desde su casilla. Puede ser para usted o para un estudiante que representa."
      />
      {error === undefined ? null : (
        <Aviso key={error.vez} tono="error">
          {error.mensaje}
        </Aviso>
      )}
      <fieldset className="flex flex-col gap-2">
        <legend className="mb-1 text-base font-semibold">El trámite es</legend>
        <Opcion nombre="para-quien" valor="propio" elegido={esPropio} alElegir={() => setParaQuien('propio')}>
          Para mí
        </Opcion>
        <Opcion nombre="para-quien" valor="representacion" elegido={paraQuien === 'representacion'} alElegir={() => setParaQuien('representacion')}>
          Para un estudiante que represento
        </Opcion>
      </fieldset>

      {paraQuien === 'representacion' ? (
        <>
          <CampoDeFormulario etiqueta="Nombres y apellidos del estudiante" autoComplete="off" value={nombres} onChange={(e) => setNombres(e.target.value)} />
          <CampoDeFormulario
            etiqueta="DNI del estudiante"
            ayuda="8 dígitos. Se escribe como dato y no se pide copia del DNI."
            inputMode="numeric"
            maxLength={8}
            autoComplete="off"
            value={dni}
            onChange={(e) => setDni(e.target.value.replace(/\D/g, ''))}
          />
          <div className="flex flex-col gap-1.5">
            <label htmlFor="relacion" className="text-base font-semibold text-tinta-sepia">
              Su relación con el estudiante
            </label>
            <select
              id="relacion"
              value={relacion}
              onChange={(e) => setRelacion(e.target.value as Relacion | '')}
              className="min-h-11 rounded-control border-2 border-borde-campo bg-papel-claro px-3 py-2 text-campo focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
            >
              <option value="">Elija una opción</option>
              <option value="padre">Padre</option>
              <option value="madre">Madre</option>
              <option value="apoderado">Apoderado</option>
            </select>
            {relacion === 'apoderado' ? <p className="text-sm text-tinta-tenue">Como apoderado, le pediremos una carta poder simple.</p> : null}
          </div>
        </>
      ) : null}

      {paraQuien === undefined ? null : (
        <fieldset className="flex flex-col gap-2">
          <legend className="mb-1 text-base font-semibold">{esPropio ? 'Usted es' : 'El estudiante es'}</legend>
          <Opcion nombre="situacion" valor="estudiante" elegido={situacion === 'estudiante'} alElegir={() => setSituacion('estudiante')}>
            Estudiante
          </Opcion>
          <Opcion nombre="situacion" valor="exalumno" elegido={situacion === 'exalumno'} alElegir={() => setSituacion('exalumno')}>
            Exalumno
          </Opcion>
          {situacion === 'estudiante' ? (
            <CampoDeFormulario etiqueta="Grado" ayuda="Por ejemplo, 3.º de secundaria." value={grado} onChange={(e) => setGrado(e.target.value)} />
          ) : null}
          {situacion === 'exalumno' ? (
            <CampoDeFormulario etiqueta="Año de egreso" inputMode="numeric" maxLength={4} value={anioEgreso} onChange={(e) => setAnioEgreso(e.target.value.replace(/\D/g, ''))} />
          ) : null}
        </fieldset>
      )}

      <Boton type="submit" cargando={crear.isPending} anchoCompleto>
        {crear.isPending ? 'Guardando…' : 'Continuar'}
      </Boton>
    </form>
  )
}
