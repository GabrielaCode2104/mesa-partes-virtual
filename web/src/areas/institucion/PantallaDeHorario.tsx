/*
 * Pantalla 26: horario de atención (T126, FR-030). Un tramo por día: se marca el día, se indica la apertura y el cierre, y el
 * cierre debe ser posterior a la apertura. Si la API entrega más de un tramo en un día, los adicionales se conservan al guardar
 * (esta pantalla edita el primero de cada día y no los pierde). Los cambios quedan registrados en la auditoría.
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type SyntheticEvent } from 'react'
import { clienteDeApi, resolver } from '../../api/cliente'
import type { components } from '../../api/esquema'
import { Aviso, Boton, cn } from '../../componentes'
import { CAJA_DE_TABLA, CabeceraDeSeccion, CELDA, CELDA_DE_ENCABEZADO, ErrorDeCarga, mensajeDe, SinSesion } from './comunes'
import { DIAS_DE_LA_SEMANA } from './formatos'
import { CLAVE_DEL_HORARIO } from './PantallaDePersonal'

type Tramo = components['schemas']['Horario']['tramos'][number]

interface DiaEditable {
  atiende: boolean
  apertura: string
  cierre: string
  /** Tramos del mismo día después del primero: no se editan aquí, pero se conservan. */
  adicionales: Tramo[]
}

const APERTURA_POR_DEFECTO = '07:30'
const CIERRE_POR_DEFECTO = '13:30'

const CAMPO_DE_HORA =
  'w-32 min-h-11 rounded-control border-2 border-borde-campo bg-papel-claro px-2.5 py-2 font-texto text-campo text-tinta-sepia disabled:bg-papel-viejo disabled:text-tinta-suave aria-invalid:border-lacre focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia'

function recortar(hora: string): string {
  return hora.slice(0, 5)
}

function aDias(tramos: readonly Tramo[]): DiaEditable[] {
  return DIAS_DE_LA_SEMANA.map((_nombre, indice) => {
    const delDia = tramos.filter((tramo) => tramo.diaSemana === indice + 1).sort((a, b) => a.horaApertura.localeCompare(b.horaApertura))
    const [primero, ...adicionales] = delDia
    return {
      atiende: primero !== undefined,
      apertura: primero === undefined ? APERTURA_POR_DEFECTO : recortar(primero.horaApertura),
      cierre: primero === undefined ? CIERRE_POR_DEFECTO : recortar(primero.horaCierre),
      adicionales,
    }
  })
}

function aTramos(dias: readonly DiaEditable[]): Tramo[] {
  return dias.flatMap((dia, indice) =>
    dia.atiende ? [{ diaSemana: indice + 1, horaApertura: dia.apertura, horaCierre: dia.cierre }, ...dia.adicionales] : [],
  )
}

function esInvalido(dia: DiaEditable): boolean {
  return dia.atiende && (dia.apertura === '' || dia.cierre === '' || dia.cierre <= dia.apertura)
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
        descripcion="Marque los días en que atiende e indique la hora de apertura y de cierre. El cierre debe ser posterior a la apertura y los tramos de un mismo día no pueden superponerse."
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

function EditorDeHorario({ cliente, inicial }: { cliente: typeof clienteDeApi; inicial: DiaEditable[] }) {
  const consultas = useQueryClient()
  const [base, setBase] = useState(inicial)
  const [dias, setDias] = useState(inicial)
  const [conError, setConError] = useState(false)
  const [mensajeDelCliente, setMensajeDelCliente] = useState<string | null>(null)
  const [guardado, setGuardado] = useState(false)

  const guardar = useMutation({
    mutationFn: () => resolver(cliente.PUT('/admin/horario', { body: { tramos: aTramos(dias) } })),
    onSuccess: async () => {
      await consultas.invalidateQueries({ queryKey: CLAVE_DEL_HORARIO })
      setBase(dias)
      setGuardado(true)
    },
  })

  function cambiar(indice: number, cambio: Partial<DiaEditable>) {
    setDias((actuales) => actuales.map((dia, i) => (i === indice ? { ...dia, ...cambio } : dia)))
  }

  function enviar(evento: SyntheticEvent) {
    evento.preventDefault()
    setGuardado(false)
    const primerInvalido = dias.findIndex(esInvalido)
    if (primerInvalido >= 0) {
      setConError(true)
      setMensajeDelCliente(
        `El horario no es válido: el ${DIAS_DE_LA_SEMANA[primerInvalido]} el cierre debe ser posterior a la apertura. No se guardó ningún cambio.`,
      )
      return
    }
    setConError(false)
    setMensajeDelCliente(null)
    guardar.mutate()
  }

  function descartar() {
    setDias(base)
    setConError(false)
    setMensajeDelCliente(null)
    setGuardado(false)
    guardar.reset()
  }

  return (
    <form noValidate onSubmit={enviar} className="flex flex-col gap-4">
      {mensajeDelCliente !== null ? <Aviso tono="error">{mensajeDelCliente}</Aviso> : null}
      {guardar.isError ? <Aviso tono="error">{mensajeDe(guardar.error)}</Aviso> : null}
      {guardado ? <Aviso tono="exito">Horario guardado. Los cambios quedan registrados en la auditoría.</Aviso> : null}
      <div className={cn(CAJA_DE_TABLA, 'max-w-3xl')}>
        <table className="w-full min-w-[32rem] border-collapse">
          <thead>
            <tr>
              <th scope="col" className={CELDA_DE_ENCABEZADO}>DÍA</th>
              <th scope="col" className={CELDA_DE_ENCABEZADO}>ATIENDE</th>
              <th scope="col" className={CELDA_DE_ENCABEZADO}>APERTURA</th>
              <th scope="col" className={CELDA_DE_ENCABEZADO}>CIERRE</th>
            </tr>
          </thead>
          <tbody>
            {dias.map((dia, indice) => {
              const nombre = DIAS_DE_LA_SEMANA[indice] ?? ''
              const invalido = conError && esInvalido(dia)
              return (
                <tr key={nombre}>
                  <th scope="row" className={cn(CELDA, 'text-left font-normal capitalize')}>
                    {nombre}
                  </th>
                  <td className={CELDA}>
                    <input
                      type="checkbox"
                      aria-label={`Atiende el ${nombre}`}
                      checked={dia.atiende}
                      onChange={(evento) => cambiar(indice, { atiende: evento.target.checked })}
                      className="size-6 accent-lacre focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
                    />
                  </td>
                  <td className={CELDA}>
                    <input
                      type="time"
                      aria-label={`Apertura del ${nombre}`}
                      value={dia.apertura}
                      disabled={!dia.atiende}
                      aria-invalid={invalido || undefined}
                      onChange={(evento) => cambiar(indice, { apertura: evento.target.value })}
                      className={CAMPO_DE_HORA}
                    />
                  </td>
                  <td className={CELDA}>
                    <input
                      type="time"
                      aria-label={`Cierre del ${nombre}`}
                      value={dia.cierre}
                      disabled={!dia.atiende}
                      aria-invalid={invalido || undefined}
                      onChange={(evento) => cambiar(indice, { cierre: evento.target.value })}
                      className={CAMPO_DE_HORA}
                    />
                  </td>
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
      <div className="flex flex-wrap gap-3">
        <Boton type="submit" cargando={guardar.isPending}>
          {guardar.isPending ? 'Guardando…' : 'Guardar horario'}
        </Boton>
        <Boton variante="secundario" onClick={descartar}>
          Descartar cambios
        </Boton>
      </div>
    </form>
  )
}
