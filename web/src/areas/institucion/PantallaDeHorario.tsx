/*
 * Pantalla 26: horario de atención (T126, T170, FR-030). Cada día admite uno o varios tramos (por ejemplo, de 8:00 a 13:00 y de
 * 14:00 a 17:00 cuando se cierra para el refrigerio): se marca el día, se indica la apertura y el cierre de cada tramo, se
 * agregan o se quitan tramos y se puede copiar el horario de un día a los demás días marcados. Antes de enviar se valida que el
 * cierre de cada tramo sea posterior a su apertura y que los tramos de un día no se crucen (un tramo puede empezar justo cuando
 * termina el anterior), igual que lo hace la API. Los cambios quedan registrados en la auditoría.
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type SyntheticEvent } from 'react'
import { Link } from 'react-router'
import { clienteDeApi, resolver } from '../../api/cliente'
import { ErrorDeApi } from '../../api/errores'
import type { components } from '../../api/esquema'
import { Aviso, Boton, cn } from '../../componentes'
import { RUTAS } from '../../rutas/areas'
import { CAJA_DE_TABLA, CabeceraDeSeccion, CELDA, CELDA_DE_ENCABEZADO, ErrorDeCarga, mensajeDe, SinSesion } from './comunes'
import { DIAS_DE_LA_SEMANA } from './formatos'
import { CLAVE_DEL_HORARIO } from './PantallaDePersonal'

type Tramo = components['schemas']['Horario']['tramos'][number]

interface TramoEditable {
  apertura: string
  cierre: string
}

interface DiaEditable {
  atiende: boolean
  /** Siempre hay al menos uno: un día sin atención se desmarca, no se deja sin tramos. */
  tramos: TramoEditable[]
}

const TRAMO_POR_DEFECTO: TramoEditable = { apertura: '07:30', cierre: '13:30' }
const ORDINALES = ['primer', 'segundo', 'tercer', 'cuarto', 'quinto', 'sexto', 'séptimo', 'octavo']
const MENSAJE_SIN_CAMBIOS = 'No se guardó ningún cambio.'

const CAMPO_DE_HORA =
  'w-32 min-h-11 rounded-control border-2 border-borde-campo bg-papel-claro px-2.5 py-2 font-texto text-campo text-tinta-sepia disabled:bg-papel-viejo disabled:text-tinta-suave aria-invalid:border-lacre focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia'

interface TramiteActivo {
  id: string
  nombre: string
}

/** Trámites activos que impiden vaciar el horario (FR-264): el 409 los trae en `tramitesActivos` y su total en `totalTramitesActivos`. */
function tramitesActivosDelError(error: unknown): { lista: TramiteActivo[]; total: number } | null {
  if (!(error instanceof ErrorDeApi) || error.codigo !== 'horario_con_tramites_activos') {
    return null
  }
  const lista = Array.isArray(error.extensiones['tramitesActivos']) ? (error.extensiones['tramitesActivos'] as TramiteActivo[]) : []
  const total = typeof error.extensiones['totalTramitesActivos'] === 'number' ? error.extensiones['totalTramitesActivos'] : lista.length
  return { lista, total }
}

/** Error al guardar el horario; con trámites activos lista cuáles son y lleva a desactivarlos (RNF-16). */
function ErrorAlGuardar({ error }: { error: unknown }) {
  const activos = tramitesActivosDelError(error)
  if (activos === null) {
    return <Aviso tono="error">{mensajeDe(error)}</Aviso>
  }
  const restantes = activos.total - activos.lista.length
  return (
    <Aviso tono="error">
      <p>{mensajeDe(error)}</p>
      <ul className="my-2 list-disc pl-5">
        {activos.lista.map((tramite) => (
          <li key={tramite.id}>{tramite.nombre}</li>
        ))}
      </ul>
      {restantes > 0 ? <p>{`y ${restantes} más`}</p> : null}
      <Link to={RUTAS.institucion.tramites} className="mt-2 inline-block min-h-11 py-2 text-lacre underline">
        Ir a Trámites para desactivarlos
      </Link>
    </Aviso>
  )
}

/** «sábado y domingo», «lunes, sábado y domingo»: los días en minúscula unidos como se leen. */
function listaDeDias(nombres: readonly string[]): string {
  if (nombres.length <= 1) {
    return nombres.join('')
  }
  return `${nombres.slice(0, -1).join(', ')} y ${nombres[nombres.length - 1] ?? ''}`
}

function ordinal(numero: number): string {
  return ORDINALES[numero - 1] ?? `tramo ${numero}`
}

function recortar(hora: string): string {
  return hora.slice(0, 5)
}

function aMinutos(hora: string): number {
  const [horas = 0, minutos = 0] = hora.split(':').map(Number)
  return horas * 60 + minutos
}

function aHora(minutos: number): string {
  const limitado = Math.min(Math.max(minutos, 0), 23 * 60 + 59)
  return `${String(Math.floor(limitado / 60)).padStart(2, '0')}:${String(limitado % 60).padStart(2, '0')}`
}

function aDias(tramos: readonly Tramo[]): DiaEditable[] {
  return DIAS_DE_LA_SEMANA.map((_nombre, indice) => {
    const delDia = tramos
      .filter((tramo) => tramo.diaSemana === indice + 1)
      .sort((a, b) => a.horaApertura.localeCompare(b.horaApertura))
      .map((tramo) => ({ apertura: recortar(tramo.horaApertura), cierre: recortar(tramo.horaCierre) }))
    return { atiende: delDia.length > 0, tramos: delDia.length > 0 ? delDia : [{ ...TRAMO_POR_DEFECTO }] }
  })
}

function aTramos(dias: readonly DiaEditable[]): Tramo[] {
  return dias.flatMap((dia, indice) =>
    dia.atiende ? dia.tramos.map((tramo) => ({ diaSemana: indice + 1, horaApertura: tramo.apertura, horaCierre: tramo.cierre })) : [],
  )
}

/** Tramo que se propone al agregar uno: la tarde (14:00) o, si el último cierra más tarde, desde ese cierre, con tres horas. */
function tramoNuevo(tramos: readonly TramoEditable[]): TramoEditable {
  const ultimoCierre = Math.max(...tramos.map((tramo) => aMinutos(tramo.cierre || '00:00')))
  const apertura = Math.max(14 * 60, ultimoCierre)
  return { apertura: aHora(apertura), cierre: aHora(apertura + 3 * 60) }
}

function cierreInvalido(tramo: TramoEditable): boolean {
  return tramo.apertura === '' || tramo.cierre === '' || tramo.cierre <= tramo.apertura
}

/**
 * Primer problema de un día, con el motivo y los campos que lo causan (`posición:apertura` o `posición:cierre`); nulo si el día es
 * válido. Un cierre que no es posterior a su apertura marca las dos horas del tramo; un cruce marca el cierre del tramo anterior y
 * la apertura del que empieza antes de tiempo.
 */
function problemaDelDia(dia: DiaEditable): { motivo: 'cierre' | 'cruce'; tramos: number[]; campos: string[] } | null {
  const sinCierre = dia.tramos.findIndex(cierreInvalido)
  if (sinCierre >= 0) {
    return { motivo: 'cierre', tramos: [sinCierre], campos: [`${sinCierre}:apertura`, `${sinCierre}:cierre`] }
  }
  const ordenados = dia.tramos.map((tramo, posicion) => ({ ...tramo, posicion })).sort((a, b) => a.apertura.localeCompare(b.apertura))
  for (let i = 1; i < ordenados.length; i += 1) {
    const anterior = ordenados[i - 1]
    const actual = ordenados[i]
    if (anterior !== undefined && actual !== undefined && actual.apertura < anterior.cierre) {
      return {
        motivo: 'cruce',
        tramos: [anterior.posicion, actual.posicion],
        campos: [`${anterior.posicion}:cierre`, `${actual.posicion}:apertura`],
      }
    }
  }
  return null
}

function mensajeDelProblema(nombre: string, dia: DiaEditable, problema: NonNullable<ReturnType<typeof problemaDelDia>>): string {
  if (problema.motivo === 'cruce') {
    return `El horario no es válido. Dos tramos del ${nombre} se cruzan. El segundo debe empezar cuando el primero termina o después. ${MENSAJE_SIN_CAMBIOS}`
  }
  const donde = dia.tramos.length > 1 ? `, en el ${ordinal((problema.tramos[0] ?? 0) + 1)} tramo,` : ''
  return `El horario no es válido. El ${nombre}${donde} el cierre debe ser posterior a la apertura. ${MENSAJE_SIN_CAMBIOS}`
}

export interface PropiedadesDelHorario {
  cliente?: typeof clienteDeApi
}

export function PantallaDeHorario({ cliente = clienteDeApi }: PropiedadesDelHorario) {
  const horario = useQuery({ queryKey: CLAVE_DEL_HORARIO, queryFn: () => resolver(cliente.GET('/admin/horario')) })

  return (
    <div className="flex flex-col gap-5">
      <CabeceraDeSeccion
        titulo="Horario de atención"
        descripcion="Marque los días en que atiende e indique la hora de apertura y de cierre de cada tramo. Si cierra al mediodía para el refrigerio, agregue un segundo tramo para la tarde. Los tramos de un mismo día no pueden cruzarse y cada cierre debe ser posterior a su apertura."
      />
      {horario.isError ? (
        <>
          <SinSesion error={horario.error} />
          <ErrorDeCarga error={horario.error} alReintentar={() => void horario.refetch()} />
        </>
      ) : horario.isPending ? (
        <p role="status" aria-busy="true" className="py-6 text-base">
          Cargando el horario…
        </p>
      ) : (
        <EditorDeHorario cliente={cliente} inicial={aDias(horario.data.tramos)} />
      )}
    </div>
  )
}

function AccionDelTramo({ etiqueta, alPulsar, deshabilitada = false, children }: { etiqueta: string; alPulsar: () => void; deshabilitada?: boolean; children: string }) {
  return (
    <button
      type="button"
      aria-label={etiqueta}
      onClick={alPulsar}
      disabled={deshabilitada}
      className="min-h-11 px-1.5 py-2 text-left text-sm leading-snug text-lacre underline disabled:cursor-not-allowed disabled:text-tinta-tenue disabled:no-underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
    >
      {children}
    </button>
  )
}

function EditorDeHorario({ cliente, inicial }: { cliente: typeof clienteDeApi; inicial: DiaEditable[] }) {
  const consultas = useQueryClient()
  const [base, setBase] = useState(inicial)
  const [dias, setDias] = useState(inicial)
  const [conError, setConError] = useState(false)
  const [mensajeDelCliente, setMensajeDelCliente] = useState<string | null>(null)
  const [aviso, setAviso] = useState<string | null>(null)
  const [guardado, setGuardado] = useState(false)
  const [confirmando, setConfirmando] = useState(false)
  const diasSinMarcar = dias.flatMap((dia, indice) => (dia.atiende ? [] : [DIAS_DE_LA_SEMANA[indice] ?? '']))

  const guardar = useMutation({
    mutationFn: () => resolver(cliente.PUT('/admin/horario', { body: { tramos: aTramos(dias) } })),
    onSuccess: async () => {
      await consultas.invalidateQueries({ queryKey: CLAVE_DEL_HORARIO })
      setBase(dias)
      setGuardado(true)
    },
  })

  function cambiarDia(indice: number, cambio: (dia: DiaEditable) => DiaEditable) {
    setAviso(null)
    setConfirmando(false)
    setDias((actuales) => actuales.map((dia, i) => (i === indice ? cambio(dia) : dia)))
  }

  function cambiarTramo(indice: number, posicion: number, cambio: Partial<TramoEditable>) {
    cambiarDia(indice, (dia) => ({ ...dia, tramos: dia.tramos.map((tramo, p) => (p === posicion ? { ...tramo, ...cambio } : tramo)) }))
  }

  function copiar(indice: number) {
    const origen = dias[indice]
    const nombre = DIAS_DE_LA_SEMANA[indice] ?? ''
    if (origen === undefined || !dias.some((dia, i) => i !== indice && dia.atiende)) {
      setAviso('No hay otros días marcados. Marque primero los días a los que quiere copiar el horario.')
      return
    }
    setDias((actuales) =>
      actuales.map((dia, i) => (i !== indice && dia.atiende ? { ...dia, tramos: origen.tramos.map((tramo) => ({ ...tramo })) } : dia)),
    )
    setAviso(`Se copió el horario del ${nombre} a los demás días marcados. Revíselo y pulse «Guardar horario» para conservarlo.`)
  }

  function enviar(evento: SyntheticEvent) {
    evento.preventDefault()
    setGuardado(false)
    setAviso(null)
    const indiceInvalido = dias.findIndex((dia) => dia.atiende && problemaDelDia(dia) !== null)
    const invalido = dias[indiceInvalido]
    const problema = invalido === undefined ? null : problemaDelDia(invalido)
    if (invalido !== undefined && problema !== null) {
      setConError(true)
      setMensajeDelCliente(mensajeDelProblema(DIAS_DE_LA_SEMANA[indiceInvalido] ?? '', invalido, problema))
      return
    }
    setConError(false)
    setMensajeDelCliente(null)
    // T509 (FR-322): con algún día sin marcar se pide confirmar antes de enviar, porque ese día quedará sin atención.
    if (!confirmando && dias.some((dia) => !dia.atiende)) {
      setConfirmando(true)
      return
    }
    setConfirmando(false)
    guardar.mutate()
  }

  function descartar() {
    setConfirmando(false)
    setDias(base)
    setConError(false)
    setMensajeDelCliente(null)
    setAviso(null)
    setGuardado(false)
    guardar.reset()
  }

  return (
    <form noValidate onSubmit={enviar} className="flex flex-col gap-4">
      {mensajeDelCliente !== null ? <Aviso tono="error">{mensajeDelCliente}</Aviso> : null}
      {guardar.isError ? <ErrorAlGuardar error={guardar.error} /> : null}
      {aviso !== null ? <Aviso tono="exito">{aviso}</Aviso> : null}
      {guardado ? <Aviso tono="exito">Horario guardado. Los cambios quedan registrados en la auditoría.</Aviso> : null}
      <div className={CAJA_DE_TABLA}>
        <table className="w-full border-collapse max-md:min-w-[48rem]">
          <thead>
            <tr>
              <th scope="col" className={CELDA_DE_ENCABEZADO}>DÍA</th>
              <th scope="col" className={CELDA_DE_ENCABEZADO}>TRAMOS DE ATENCIÓN</th>
              <th scope="col" className={CELDA_DE_ENCABEZADO}>
                <span className="sr-only">Acciones del día</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {dias.map((dia, indice) => {
              const nombre = DIAS_DE_LA_SEMANA[indice] ?? ''
              const problema = conError && dia.atiende ? problemaDelDia(dia) : null
              return (
                <tr key={nombre}>
                  <th scope="row" className={cn(CELDA, 'text-left font-normal')}>
                    <label className="flex items-center gap-2.5 font-semibold capitalize">
                      <input
                        type="checkbox"
                        aria-label={`Atiende el ${nombre}`}
                        checked={dia.atiende}
                        onChange={(evento) => cambiarDia(indice, (actual) => ({ ...actual, atiende: evento.target.checked }))}
                        className="size-6 accent-lacre focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
                      />
                      {nombre}
                    </label>
                  </th>
                  <td className={CELDA}>
                    <div className="flex flex-wrap gap-x-6 gap-y-1">
                      {dia.tramos.map((tramo, posicion) => {
                        const cual = ordinal(posicion + 1)
                        return (
                          <div key={posicion} className="flex items-center gap-1.5">
                            <input
                              type="time"
                              aria-label={`Apertura del ${cual} tramo del ${nombre}`}
                              value={tramo.apertura}
                              disabled={!dia.atiende}
                              aria-invalid={problema?.campos.includes(`${posicion}:apertura`) === true || undefined}
                              onChange={(evento) => cambiarTramo(indice, posicion, { apertura: evento.target.value })}
                              className={CAMPO_DE_HORA}
                            />
                            <span aria-hidden="true">a</span>
                            <input
                              type="time"
                              aria-label={`Cierre del ${cual} tramo del ${nombre}`}
                              value={tramo.cierre}
                              disabled={!dia.atiende}
                              aria-invalid={problema?.campos.includes(`${posicion}:cierre`) === true || undefined}
                              onChange={(evento) => cambiarTramo(indice, posicion, { cierre: evento.target.value })}
                              className={CAMPO_DE_HORA}
                            />
                            {dia.atiende ? (
                              <AccionDelTramo
                                etiqueta={`Quitar tramo, ${cual} tramo del ${nombre}`}
                                deshabilitada={dia.tramos.length === 1}
                                alPulsar={() => cambiarDia(indice, (actual) => ({ ...actual, tramos: actual.tramos.filter((_t, p) => p !== posicion) }))}
                              >
                                Quitar tramo
                              </AccionDelTramo>
                            ) : null}
                          </div>
                        )
                      })}
                    </div>
                  </td>
                  <td className={cn(CELDA, 'w-56')}>
                    <div className="flex flex-col">
                      <AccionDelTramo
                        etiqueta={`Agregar tramo al ${nombre}`}
                        deshabilitada={!dia.atiende}
                        alPulsar={() => cambiarDia(indice, (actual) => ({ ...actual, tramos: [...actual.tramos, tramoNuevo(actual.tramos)] }))}
                      >
                        Agregar tramo
                      </AccionDelTramo>
                      {dia.atiende ? (
                        <AccionDelTramo etiqueta={`Copiar este horario a los demás días marcados, desde el ${nombre}`} alPulsar={() => copiar(indice)}>
                          Copiar este horario a los demás días marcados
                        </AccionDelTramo>
                      ) : null}
                    </div>
                  </td>
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
      {confirmando ? (
        <div className="flex flex-col gap-3">
          <Aviso>
            <p className="font-semibold">Los días sin marcar quedarán sin atención</p>
            <p>{`Sin atención ${listaDeDias(diasSinMarcar)}. Los expedientes no correrán plazos esos días. ¿Desea guardar así el horario?`}</p>
          </Aviso>
          <div className="flex flex-wrap gap-3">
            <Boton type="submit" cargando={guardar.isPending}>
              Guardar de todos modos
            </Boton>
            <Boton variante="secundario" onClick={() => setConfirmando(false)}>
              Revisar el horario
            </Boton>
          </div>
        </div>
      ) : (
        <div className="flex flex-wrap gap-3">
          <Boton type="submit" cargando={guardar.isPending}>
            {guardar.isPending ? 'Guardando…' : 'Guardar horario'}
          </Boton>
          <Boton variante="secundario" onClick={descartar}>
            Descartar cambios
          </Boton>
        </div>
      )}
    </form>
  )
}
