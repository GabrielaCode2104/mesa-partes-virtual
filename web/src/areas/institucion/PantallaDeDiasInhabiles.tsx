/*
 * Pantalla 27: días inhábiles (T126, FR-031). En estas fechas la institución no atiende; no se admiten fechas pasadas ni dos días
 * en la misma fecha. El formulario sirve para agregar y para editar.
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type SyntheticEvent } from 'react'
import { clienteDeApi, resolver } from '../../api/cliente'
import { ErrorDeApi } from '../../api/errores'
import type { components } from '../../api/esquema'
import { Aviso, Boton, CampoDeFormulario, EstadoVacio } from '../../componentes'
import { CAJA_DE_TABLA, CabeceraDeSeccion, CELDA, CELDA_DE_ENCABEZADO, ErrorDeCarga, mensajeDe, SinSesion } from './comunes'
import { fechaDelDia } from '../../api/formatoDeFechas'
import { hoyLocal } from './formatos'
import { CLAVE_DE_LOS_DIAS } from './PantallaDePersonal'

type DiaInhabil = components['schemas']['DiaInhabil']

const FECHA_PASADA = 'No se pueden registrar fechas pasadas. Elija hoy o una fecha posterior.'
const FECHA_REPETIDA = 'Ya existe un día inhábil en esa fecha. Edite el existente o elija otra fecha.'
const MOTIVO_INVALIDO = 'El motivo debe tener entre 3 y 150 caracteres.'

const ACCION_DE_LA_FILA =
  'min-h-11 px-1.5 py-2 text-base text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia'

interface Errores {
  fecha?: string
  motivo?: string
}

export interface PropiedadesDeLosDias {
  cliente?: typeof clienteDeApi
}

export function PantallaDeDiasInhabiles({ cliente = clienteDeApi }: PropiedadesDeLosDias) {
  const consultas = useQueryClient()
  const [fecha, setFecha] = useState('')
  const [motivo, setMotivo] = useState('')
  const [editando, setEditando] = useState<DiaInhabil | null>(null)
  const [errores, setErrores] = useState<Errores>({})
  const [aviso, setAviso] = useState<string | null>(null)

  const lista = useQuery({ queryKey: CLAVE_DE_LOS_DIAS, queryFn: () => resolver(cliente.GET('/admin/dias-inhabiles')) })

  const guardar = useMutation({
    mutationFn: (datos: { fecha: string; motivo: string }) =>
      editando === null
        ? resolver(cliente.POST('/admin/dias-inhabiles', { body: datos }))
        : resolver(cliente.PUT('/admin/dias-inhabiles/{diaId}', { params: { path: { diaId: editando.id } }, body: datos })),
    onSuccess: async (dia) => {
      await consultas.invalidateQueries({ queryKey: CLAVE_DE_LOS_DIAS })
      setAviso(`Día inhábil ${editando === null ? 'registrado' : 'actualizado'} para el ${fechaDelDia(dia.fecha)} (${dia.motivo}).`)
      setEditando(null)
      setFecha('')
      setMotivo('')
    },
    onError: (error) => {
      if (error instanceof ErrorDeApi && error.codigo === 'fecha_pasada') {
        setErrores({ fecha: FECHA_PASADA })
      } else if (error instanceof ErrorDeApi && error.codigo === 'dia_inhabil_duplicado') {
        setErrores({ fecha: FECHA_REPETIDA })
      }
    },
  })
  const eliminar = useMutation({
    mutationFn: (dia: DiaInhabil) => resolver(cliente.DELETE('/admin/dias-inhabiles/{diaId}', { params: { path: { diaId: dia.id } } })),
    onSuccess: async (_respuesta, dia) => {
      await consultas.invalidateQueries({ queryKey: CLAVE_DE_LOS_DIAS })
      setAviso(`Día inhábil del ${fechaDelDia(dia.fecha)} eliminado.`)
    },
  })

  function enviar(evento: SyntheticEvent) {
    evento.preventDefault()
    const encontrados: Errores = {}
    if (fecha === '' || fecha < hoyLocal()) {
      encontrados.fecha = fecha === '' ? 'Elija la fecha del día inhábil.' : FECHA_PASADA
    }
    const texto = motivo.trim()
    if (texto.length < 3 || texto.length > 150) {
      encontrados.motivo = MOTIVO_INVALIDO
    }
    setErrores(encontrados)
    if (Object.keys(encontrados).length > 0) {
      return
    }
    setAviso(null)
    guardar.mutate({ fecha, motivo: texto })
  }

  if (lista.isError) {
    return (
      <>
        <SinSesion error={lista.error} />
        <ErrorDeCarga error={lista.error} alReintentar={() => void lista.refetch()} />
      </>
    )
  }

  const errorGeneral = [guardar.error, eliminar.error].find(
    (error) => error !== null && !(error instanceof ErrorDeApi && ['fecha_pasada', 'dia_inhabil_duplicado'].includes(error.codigo)),
  )
  const dias = [...(lista.data ?? [])].sort((a, b) => a.fecha.localeCompare(b.fecha))

  return (
    <div className="flex flex-col gap-5">
      <CabeceraDeSeccion titulo="Días inhábiles" descripcion="En estas fechas la institución no atiende. No se pueden registrar fechas pasadas." />
      {aviso !== null ? <Aviso tono="exito">{aviso}</Aviso> : null}
      {errorGeneral !== undefined && errorGeneral !== null ? <Aviso tono="error">{mensajeDe(errorGeneral)}</Aviso> : null}
      <div className="flex flex-wrap items-start gap-6">
        <div className="min-w-0 flex-[999_1_26rem]">
          {lista.isPending ? (
            <p role="status" aria-busy="true" className="py-6 text-base">
              Cargando los días inhábiles…
            </p>
          ) : dias.length === 0 ? (
            <div className="rounded-tarjeta border-2 border-dashed border-dorado bg-papel-claro">
              <EstadoVacio
                titulo="No hay días inhábiles próximos"
                descripcion="Registre feriados y otras fechas sin atención con el formulario."
              />
            </div>
          ) : (
            <div className={CAJA_DE_TABLA}>
              <table className="w-full min-w-[28rem] border-collapse">
                <thead>
                  <tr>
                    <th scope="col" className={CELDA_DE_ENCABEZADO}>FECHA</th>
                    <th scope="col" className={CELDA_DE_ENCABEZADO}>MOTIVO</th>
                    <th scope="col" className={CELDA_DE_ENCABEZADO}>
                      <span className="sr-only">Acciones</span>
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {dias.map((dia) => (
                    <tr key={dia.id}>
                      <td className={CELDA}>{fechaDelDia(dia.fecha)}</td>
                      <td className={CELDA}>{dia.motivo}</td>
                      <td className={CELDA}>
                        <button
                          type="button"
                          className={ACCION_DE_LA_FILA}
                          aria-label={`Editar el día ${fechaDelDia(dia.fecha)}`}
                          onClick={() => {
                            setAviso(null)
                            setErrores({})
                            setEditando(dia)
                            setFecha(dia.fecha)
                            setMotivo(dia.motivo)
                          }}
                        >
                          Editar
                        </button>
                        <button
                          type="button"
                          className={ACCION_DE_LA_FILA}
                          aria-label={`Eliminar el día ${fechaDelDia(dia.fecha)}`}
                          disabled={eliminar.isPending}
                          onClick={() => {
                            setAviso(null)
                            eliminar.mutate(dia)
                          }}
                        >
                          Eliminar
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
        <section aria-labelledby="formulario-de-dia" className="flex min-w-0 flex-[1_1_18rem] flex-col gap-3.5 rounded-tarjeta bg-papel-viejo p-4">
          <h2 id="formulario-de-dia" className="font-titulo text-lg">
            {editando === null ? 'Agregar día inhábil' : 'Editar día inhábil'}
          </h2>
          <form noValidate onSubmit={enviar} className="flex flex-col gap-3.5">
            <CampoDeFormulario
              etiqueta="Fecha"
              type="date"
              value={fecha}
              onChange={(evento) => setFecha(evento.target.value)}
              error={errores.fecha}
            />
            <CampoDeFormulario
              etiqueta="Motivo"
              ayuda="Entre 3 y 150 caracteres."
              maxLength={150}
              autoComplete="off"
              value={motivo}
              onChange={(evento) => setMotivo(evento.target.value)}
              error={errores.motivo}
            />
            <div className="flex flex-wrap gap-2.5">
              <Boton type="submit" cargando={guardar.isPending}>
                {guardar.isPending ? 'Guardando…' : editando === null ? 'Agregar día inhábil' : 'Guardar cambios'}
              </Boton>
              {editando !== null ? (
                <Boton
                  variante="secundario"
                  onClick={() => {
                    setEditando(null)
                    setFecha('')
                    setMotivo('')
                    setErrores({})
                  }}
                >
                  Cancelar edición
                </Boton>
              ) : null}
            </div>
          </form>
        </section>
      </div>
    </div>
  )
}
