/*
 * Pantalla 23: áreas de la institución (T126, FR-027). Lista con editar y desactivar, y el formulario de nueva área, que
 * también sirve para editar. Desactivar un área no borra su historial. Las áreas activas sin quien las atienda se alertan
 * arriba y se marcan en su fila (enmienda 19 del módulo 2, FR-293).
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type SyntheticEvent } from 'react'
import { clienteDeApi, resolver } from '../../api/cliente'
import type { components } from '../../api/esquema'
import { Aviso, Boton, CampoDeFormulario, EstadoVacio, Sello } from '../../componentes'
import { CAJA_DE_TABLA, CabeceraDeSeccion, CELDA, CELDA_DE_ENCABEZADO, ErrorDeCarga, mensajeDe, SinSesion } from './comunes'

type Area = components['schemas']['Area']

export const CLAVE_DE_LAS_AREAS = ['admin', 'areas'] as const

const ERROR_DEL_NOMBRE = 'El nombre del área debe tener entre 2 y 100 caracteres.'

const ACCION_DE_LA_FILA =
  'min-h-11 px-1.5 py-2 text-base text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia'

/** Un área activa sin ninguna persona con perfil activo de responsable de área o de director con ella. */
function esSinPersonal(area: Area): boolean {
  return area.activa && area.personasQueAtienden === 0
}

export interface PropiedadesDeAreas {
  cliente?: typeof clienteDeApi
}

export function PantallaDeAreas({ cliente = clienteDeApi }: PropiedadesDeAreas) {
  const consultas = useQueryClient()
  const [nombre, setNombre] = useState('')
  const [editando, setEditando] = useState<Area | null>(null)
  const [errorDelNombre, setErrorDelNombre] = useState<string | undefined>()
  const [aviso, setAviso] = useState<string | null>(null)

  const lista = useQuery({ queryKey: CLAVE_DE_LAS_AREAS, queryFn: () => resolver(cliente.GET('/admin/areas')) })

  const guardar = useMutation({
    mutationFn: (texto: string) =>
      editando === null
        ? resolver(cliente.POST('/admin/areas', { body: { nombre: texto } }))
        : resolver(
            cliente.PUT('/admin/areas/{areaId}', {
              params: { path: { areaId: editando.id } },
              body: { nombre: texto, ...(editando.descripcion === undefined ? {} : { descripcion: editando.descripcion }) },
            }),
          ),
    onSuccess: async (area) => {
      await consultas.invalidateQueries({ queryKey: CLAVE_DE_LAS_AREAS })
      setAviso(editando === null ? `Área «${area.nombre}» creada.` : `Área «${area.nombre}» actualizada.`)
      setEditando(null)
      setNombre('')
    },
  })
  const desactivar = useMutation({
    mutationFn: (area: Area) => resolver(cliente.POST('/admin/areas/{areaId}/desactivar', { params: { path: { areaId: area.id } } })),
    onSuccess: async (_respuesta, area) => {
      await consultas.invalidateQueries({ queryKey: CLAVE_DE_LAS_AREAS })
      setAviso(`Área «${area.nombre}» desactivada. Su historial se conserva.`)
    },
  })

  function enviar(evento: SyntheticEvent) {
    evento.preventDefault()
    const texto = nombre.trim()
    if (texto.length < 2 || texto.length > 100) {
      setErrorDelNombre(ERROR_DEL_NOMBRE)
      return
    }
    setErrorDelNombre(undefined)
    setAviso(null)
    guardar.mutate(texto)
  }

  function limpiar() {
    setNombre('')
    setEditando(null)
    setErrorDelNombre(undefined)
    guardar.reset()
  }

  if (lista.isError) {
    return (
      <>
        <SinSesion error={lista.error} />
        <ErrorDeCarga error={lista.error} alReintentar={() => void lista.refetch()} />
      </>
    )
  }

  const error = guardar.error ?? desactivar.error
  // Enmienda 19 del módulo 2 (FR-293): las áreas activas que nadie atiende no reciben derivaciones.
  const sinPersonal = (lista.data ?? []).filter(esSinPersonal)

  return (
    <div className="flex flex-col gap-5">
      <CabeceraDeSeccion
        titulo="Áreas de la institución"
        descripcion="Las áreas organizan al personal y reciben los trámites. Desactivar un área no borra su historial."
      />
      {aviso !== null ? <Aviso tono="exito">{aviso}</Aviso> : null}
      {error !== null ? <Aviso tono="error">{mensajeDe(error)}</Aviso> : null}
      {sinPersonal.length === 0 ? null : (
        <section aria-label="Áreas sin personal">
          <Aviso>
            <p>Nadie atiende estas áreas y no se les pueden derivar expedientes. Asigne un responsable de área o un director con esa área.</p>
            <ul className="mt-2 list-disc pl-5">
              {sinPersonal.map((area) => (
                <li key={area.id}>{area.nombre}</li>
              ))}
            </ul>
          </Aviso>
        </section>
      )}
      <div className="flex flex-wrap items-start gap-6">
        <div className="min-w-0 flex-[999_1_26rem]">
          {lista.isPending ? (
            <p role="status" aria-busy="true" className="py-6 text-base">
              Cargando las áreas…
            </p>
          ) : lista.data.length === 0 ? (
            <div className="rounded-tarjeta border-2 border-dashed border-dorado bg-papel-claro">
              <EstadoVacio
                titulo="Aún no hay áreas"
                descripcion="Cree la primera área con el formulario. Después podrá invitar al personal y asignarlo a un área."
              />
            </div>
          ) : (
            <div className={CAJA_DE_TABLA}>
              <table className="w-full min-w-[28rem] border-collapse">
                <thead>
                  <tr>
                    <th scope="col" className={CELDA_DE_ENCABEZADO}>ÁREA</th>
                    <th scope="col" className={CELDA_DE_ENCABEZADO}>ESTADO</th>
                    <th scope="col" className={CELDA_DE_ENCABEZADO}>
                      <span className="sr-only">Acciones</span>
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {lista.data.map((area) => (
                    <tr key={area.id}>
                      <td className={CELDA}>{area.nombre}</td>
                      <td className={CELDA}>
                        <Sello tono={area.activa ? 'positivo' : 'aviso'}>{area.activa ? 'ACTIVA' : 'DESACTIVADA'}</Sello>
                        {esSinPersonal(area) ? (
                          <span className="ml-2 text-sm font-semibold text-lacre">Sin personal</span>
                        ) : null}
                      </td>
                      <td className={CELDA}>
                        <button
                          type="button"
                          className={ACCION_DE_LA_FILA}
                          aria-label={`Editar el área ${area.nombre}`}
                          onClick={() => {
                            setAviso(null)
                            setErrorDelNombre(undefined)
                            setEditando(area)
                            setNombre(area.nombre)
                          }}
                        >
                          Editar
                        </button>
                        {area.activa ? (
                          <button
                            type="button"
                            className={ACCION_DE_LA_FILA}
                            aria-label={`Desactivar el área ${area.nombre}`}
                            disabled={desactivar.isPending}
                            onClick={() => {
                              setAviso(null)
                              desactivar.mutate(area)
                            }}
                          >
                            Desactivar
                          </button>
                        ) : null}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
        <section aria-labelledby="formulario-de-area" className="flex min-w-0 flex-[1_1_18rem] flex-col gap-3.5 rounded-tarjeta bg-papel-viejo p-4">
          <h2 id="formulario-de-area" className="font-titulo text-lg">
            {editando === null ? 'Nueva área' : 'Editar área'}
          </h2>
          <form noValidate onSubmit={enviar} className="flex flex-col gap-3.5">
            <CampoDeFormulario
              etiqueta="Nombre del área"
              ayuda="Entre 2 y 100 caracteres."
              maxLength={100}
              autoComplete="off"
              value={nombre}
              onChange={(evento) => setNombre(evento.target.value)}
              error={errorDelNombre}
            />
            <div className="flex flex-wrap gap-2.5">
              <Boton type="submit" cargando={guardar.isPending}>
                {guardar.isPending
                  ? editando === null
                    ? 'Creando…'
                    : 'Guardando…'
                  : editando === null
                    ? 'Crear área'
                    : 'Guardar cambios'}
              </Boton>
              <Boton variante="secundario" onClick={limpiar}>
                {editando === null ? 'Limpiar' : 'Cancelar edición'}
              </Boton>
            </div>
          </form>
        </section>
      </div>
    </div>
  )
}
