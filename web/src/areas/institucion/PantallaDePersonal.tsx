/*
 * Pantallas 7 y 25: personal de la institución y restablecimiento de su segundo factor (T126, FR-023, FR-028, FR-029). La API
 * entrega la lista ya ordenada (en memoria, porque nombres y correos están cifrados): la pantalla no la reordena. Se resumen el
 * horario y los próximos días inhábiles (pantalla 7). El restablecimiento solo se ofrece al personal activo que no es
 * administrador de la institución: a este lo restablece la plataforma (FR-040). La persona que consulta figura en la lista con
 * el sello «Usted» y sin acciones sobre sí misma (P079, T164, FR-028, FR-029).
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { Link, useLocation, useNavigate } from 'react-router'
import { clienteDeApi, resolver } from '../../api/cliente'
import { ErrorDeApi } from '../../api/errores'
import type { components } from '../../api/esquema'
import { Aviso, Boton, CampoDeFormulario, cn, Dialogo, EstadoVacio, Sello } from '../../componentes'
import { RUTAS } from '../../rutas/areas'
import {
  CAJA_DE_TABLA,
  CabeceraDeSeccion,
  CasillaDeConfirmacion,
  CELDA,
  CELDA_DE_ENCABEZADO,
  ErrorDeCarga,
  mensajeDe,
  ROLES,
  SinSesion,
} from './comunes'
import { DialogoDeBajaDelPersonal, DialogoDeCambioDelPersonal } from './DialogosDelPersonal'
import { fechaDelDia } from '../../api/formatoDeFechas'
import { hoyLocal, resumenDeHorario } from './formatos'

type Personal = components['schemas']['PersonalResumen']

export const CLAVE_DEL_PERSONAL = ['admin', 'personal'] as const
export const CLAVE_DEL_HORARIO = ['admin', 'horario'] as const
export const CLAVE_DE_LOS_DIAS = ['admin', 'dias-inhabiles'] as const

/** Estado con el que la pantalla de invitar vuelve a la lista (T167): el correo al que se envió la invitación. */
export interface EstadoDeLaLista {
  invitacionEnviadaA?: string
}

function avisoDeInvitacion(estado: unknown): string | null {
  const correo = (estado as EstadoDeLaLista | null)?.invitacionEnviadaA
  return typeof correo === 'string' && correo !== ''
    ? `Invitación enviada a ${correo}. Quedará como INVITADO en la lista hasta que active su cuenta y configure su segundo factor.`
    : null
}

const ESTADOS: Record<Personal['estado'], { texto: string; tono: 'positivo' | 'aviso' }> = {
  activo: { texto: 'ACTIVO', tono: 'positivo' },
  invitado: { texto: 'INVITADO', tono: 'aviso' },
  de_baja: { texto: 'DE BAJA', tono: 'aviso' },
}

/** Columna «Segundo factor» (T158): activo, pendiente (persona activa que aún no lo configuró) o sin configurar (invitada o de baja). */
function segundoFactorDe(persona: Personal): { texto: string; tono: 'positivo' | 'aviso' } {
  if (persona.segundoFactorActivo) {
    return { texto: 'ACTIVO', tono: 'positivo' }
  }
  return { texto: persona.estado === 'activo' ? 'PENDIENTE DE CONFIGURAR' : 'SIN CONFIGURAR', tono: 'aviso' }
}

const SIN_PERMISO = 'No tiene permiso para restablecer el segundo factor de esta cuenta. No se cambió nada.'

export interface PropiedadesDelPersonal {
  cliente?: typeof clienteDeApi
}

export function PantallaDePersonal({ cliente = clienteDeApi }: PropiedadesDelPersonal) {
  const consultas = useQueryClient()
  const [restablecer, setRestablecer] = useState<Personal | null>(null)
  const [cambiar, setCambiar] = useState<Personal | null>(null)
  const [darDeBaja, setDarDeBaja] = useState<Personal | null>(null)
  const ubicacion = useLocation()
  const navegar = useNavigate()
  const [aviso, setAviso] = useState<string | null>(() => avisoDeInvitacion(ubicacion.state))
  // El aviso viaja en el estado de la navegación; se limpia del historial para que no reaparezca al recargar la página.
  useEffect(() => {
    if (avisoDeInvitacion(ubicacion.state) !== null) {
      void navegar(ubicacion.pathname, { replace: true, state: null })
    }
  }, [navegar, ubicacion.pathname, ubicacion.state])
  const lista = useQuery({ queryKey: CLAVE_DEL_PERSONAL, queryFn: () => resolver(cliente.GET('/admin/personal')) })

  if (lista.isError) {
    return (
      <>
        <SinSesion error={lista.error} />
        <ErrorDeCarga error={lista.error} alReintentar={() => void lista.refetch()} />
      </>
    )
  }

  return (
    <div className="flex flex-col gap-5">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <CabeceraDeSeccion
          titulo="Personal de la institución"
          descripcion="Cada persona activa su cuenta con una invitación y configura su verificación en dos pasos."
        />
        <Boton asChild>
          <Link to={RUTAS.institucion.invitarPersonal}>Invitar personal</Link>
        </Boton>
      </div>

      {aviso !== null ? <Aviso tono="exito">{aviso}</Aviso> : null}

      {lista.isPending ? (
        <p role="status" aria-busy="true" className="py-6 text-base">
          Cargando el personal…
        </p>
      ) : lista.data.length === 0 ? (
        <div className="rounded-tarjeta border-2 border-dashed border-dorado bg-papel-claro">
          <EstadoVacio titulo="Aún no hay personal" descripcion="Invite a la primera persona. Recibirá un enlace por correo para activar su cuenta." />
        </div>
      ) : (
        <div className={CAJA_DE_TABLA}>
          <table className="w-full border-collapse max-md:min-w-[56rem]">
            <thead>
              <tr>
                <th scope="col" className={CELDA_DE_ENCABEZADO}>NOMBRE</th>
                <th scope="col" className={CELDA_DE_ENCABEZADO}>ROL</th>
                <th scope="col" className={CELDA_DE_ENCABEZADO}>ÁREA</th>
                <th scope="col" className={CELDA_DE_ENCABEZADO}>ESTADO</th>
                <th scope="col" className={CELDA_DE_ENCABEZADO}>SEGUNDO FACTOR</th>
                <th scope="col" className={CELDA_DE_ENCABEZADO}>
                  <span className="sr-only">Acciones</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {lista.data.map((persona) => (
                <tr key={persona.usuarioId}>
                  <td className={cn(CELDA, 'min-w-44')}>
                    {persona.nombres}
                    {persona.esUsted ? <Sello tono="aviso" className="ml-2 whitespace-nowrap">USTED</Sello> : null}
                  </td>
                  <td className={CELDA}>{ROLES[persona.rol]}</td>
                  <td className={CELDA}>{persona.areaNombre ?? '—'}</td>
                  <td className={CELDA}>
                    <Sello tono={ESTADOS[persona.estado].tono} className="whitespace-nowrap">
                      {ESTADOS[persona.estado].texto}
                    </Sello>
                  </td>
                  <td className={CELDA}>
                    <Sello tono={segundoFactorDe(persona).tono} className="whitespace-nowrap">
                      {segundoFactorDe(persona).texto}
                    </Sello>
                  </td>
                  <td className={CELDA}>
                    {persona.estado === 'activo' && persona.rol !== 'administrador_institucion' && !persona.esUsted ? (
                      <div className="flex flex-col items-start">
                        <AccionDeLaLista
                          etiqueta={`Restablecer el segundo factor de ${persona.nombres}`}
                          alPulsar={() => {
                            setAviso(null)
                            setRestablecer(persona)
                          }}
                        >
                          Restablecer segundo factor
                        </AccionDeLaLista>
                        <AccionDeLaLista
                          etiqueta={`Cambiar el rol o el área de ${persona.nombres}`}
                          alPulsar={() => {
                            setAviso(null)
                            setCambiar(persona)
                          }}
                        >
                          Cambiar rol o área
                        </AccionDeLaLista>
                        <AccionDeLaLista
                          etiqueta={`Dar de baja a ${persona.nombres}`}
                          alPulsar={() => {
                            setAviso(null)
                            setDarDeBaja(persona)
                          }}
                        >
                          Dar de baja
                        </AccionDeLaLista>
                      </div>
                    ) : (
                      // RNF-31 (regla 13, T421): una fila sin acciones lo dice, no deja la celda vacía.
                      <span className="text-tinta-suave">Sin acciones</span>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <p className="text-base">
        <Link to={RUTAS.institucion.administrados} className="inline-flex min-h-11 items-center text-lacre underline">
          Restablecer el segundo factor de un administrado
        </Link>
      </p>

      <ResumenDeLaInstitucion cliente={cliente} />

      {restablecer !== null ? (
        <DialogoDeRestablecimientoDelPersonal
          persona={restablecer}
          cliente={cliente}
          alCerrar={() => setRestablecer(null)}
          alTerminar={(mensaje) => {
            setRestablecer(null)
            setAviso(mensaje)
          }}
        />
      ) : null}
      {cambiar !== null ? (
        <DialogoDeCambioDelPersonal
          persona={cambiar}
          cliente={cliente}
          alCerrar={() => setCambiar(null)}
          alTerminar={(mensaje) => {
            setCambiar(null)
            setAviso(mensaje)
            void consultas.invalidateQueries({ queryKey: CLAVE_DEL_PERSONAL })
          }}
        />
      ) : null}

      {darDeBaja !== null ? (
        <DialogoDeBajaDelPersonal
          persona={darDeBaja}
          cliente={cliente}
          alCerrar={() => setDarDeBaja(null)}
          alTerminar={(mensaje) => {
            setDarDeBaja(null)
            setAviso(mensaje)
            void consultas.invalidateQueries({ queryKey: CLAVE_DEL_PERSONAL })
          }}
        />
      ) : null}
    </div>
  )
}

/** Acción en texto de una fila de la lista; `etiqueta` es el nombre accesible, con el nombre de la persona. */
function AccionDeLaLista({ etiqueta, alPulsar, children }: { etiqueta: string; alPulsar: () => void; children: string }) {
  return (
    <button
      type="button"
      aria-label={etiqueta}
      onClick={alPulsar}
      className="min-h-11 px-1.5 py-2 text-base text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
    >
      {children}
    </button>
  )
}

/** Resumen de la pantalla 7: el horario de atención y los dos próximos días inhábiles, con el enlace para cambiarlos. */
function ResumenDeLaInstitucion({ cliente }: { cliente: typeof clienteDeApi }) {
  const horario = useQuery({ queryKey: CLAVE_DEL_HORARIO, queryFn: () => resolver(cliente.GET('/admin/horario')) })
  const dias = useQuery({ queryKey: CLAVE_DE_LOS_DIAS, queryFn: () => resolver(cliente.GET('/admin/dias-inhabiles')) })
  const lineasDelHorario = horario.data === undefined ? [] : resumenDeHorario(horario.data.tramos)
  const proximos = (dias.data ?? [])
    .filter((dia) => dia.fecha >= hoyLocal())
    .sort((a, b) => a.fecha.localeCompare(b.fecha))
    .slice(0, 2)

  return (
    <div className="grid gap-4 sm:grid-cols-2">
      <section aria-labelledby="resumen-horario" className="rounded-tarjeta bg-papel-viejo p-4">
        <h2 id="resumen-horario" className="mb-2 font-titulo text-lg">
          Horario de atención
        </h2>
        {horario.isError ? (
          <p className="text-base">No pudimos cargar el horario.</p>
        ) : lineasDelHorario.length > 0 ? (
          <p className="text-base leading-loose">
            {lineasDelHorario.map((linea) => (
              <span key={linea} className="block">
                {linea}
              </span>
            ))}
          </p>
        ) : (
          <p className="text-base">{horario.isPending ? 'Cargando…' : 'Todavía no configuró el horario de atención.'}</p>
        )}
        <Link to={RUTAS.institucion.horario} className="mt-2 inline-flex min-h-11 items-center text-lacre underline">
          Editar horario
        </Link>
      </section>
      <section aria-labelledby="resumen-dias" className="rounded-tarjeta bg-papel-viejo p-4">
        <h2 id="resumen-dias" className="mb-2 font-titulo text-lg">
          Próximos días inhábiles
        </h2>
        {dias.isError ? (
          <p className="text-base">No pudimos cargar los días inhábiles.</p>
        ) : proximos.length > 0 ? (
          <p className="text-base leading-loose">
            {proximos.map((dia) => (
              <span key={dia.id} className="block">
                {`${fechaDelDia(dia.fecha)} · ${dia.motivo}`}
              </span>
            ))}
          </p>
        ) : (
          <p className="text-base">{dias.isPending ? 'Cargando…' : 'No hay días inhábiles próximos.'}</p>
        )}
        <Link to={RUTAS.institucion.diasInhabiles} className="mt-2 inline-flex min-h-11 items-center text-lacre underline">
          Agregar día inhábil
        </Link>
      </section>
    </div>
  )
}

interface PropiedadesDelDialogo {
  persona: Personal
  cliente: typeof clienteDeApi
  alCerrar: () => void
  alTerminar: (mensaje: string) => void
}

/** Pantalla 25: restablecer el segundo factor de una persona del personal, con confirmación explícita y aviso de auditoría. */
function DialogoDeRestablecimientoDelPersonal({ persona, cliente, alCerrar, alTerminar }: PropiedadesDelDialogo) {
  const consultas = useQueryClient()
  const [referencia, setReferencia] = useState('')
  const [confirmado, setConfirmado] = useState(false)
  const restablecer = useMutation({
    mutationFn: () => {
      const texto = referencia.trim()
      return resolver(
        cliente.POST('/admin/personal/{usuarioId}/restablecer-segundo-factor', {
          params: { path: { usuarioId: persona.usuarioId } },
          body: texto === '' ? {} : { referenciaSolicitud: texto },
        }),
      )
    },
    onSuccess: async () => {
      await consultas.invalidateQueries({ queryKey: CLAVE_DEL_PERSONAL })
      alTerminar(
        `Segundo factor de ${persona.nombres} restablecido. Deberá configurarlo de nuevo en su siguiente inicio de sesión. La acción quedó registrada en la auditoría.`,
      )
    },
  })
  const error = restablecer.error
  const mensaje = error instanceof ErrorDeApi && error.codigo === 'accion_no_permitida' ? SIN_PERMISO : error === null ? null : mensajeDe(error)

  return (
    <Dialogo titulo={`Restablecer el segundo factor de ${persona.nombres}`} alCerrar={alCerrar}>
      <div className="flex flex-col gap-4">
        <p className="text-base leading-relaxed">
          Va a quitar el segundo factor de esta persona ({ROLES[persona.rol]}). Deberá configurarlo de nuevo en su siguiente inicio de
          sesión y no podrá usar ninguna función hasta hacerlo.
        </p>
        {mensaje !== null ? <Aviso tono="error">{mensaje}</Aviso> : null}
        <CampoDeFormulario
          etiqueta="Referencia de la solicitud (opcional)"
          ayuda="Por ejemplo, el número de mensaje con el que la persona lo pidió. Máximo 200 caracteres."
          maxLength={200}
          value={referencia}
          onChange={(evento) => setReferencia(evento.target.value)}
        />
        <CasillaDeConfirmacion marcada={confirmado} alCambiar={setConfirmado}>
          Confirmo que deseo restablecer el segundo factor de esta persona.
        </CasillaDeConfirmacion>
        <Aviso tono="nota">
          <p>
            <strong>Esta acción queda registrada en la auditoría</strong> con su usuario, la fecha y la hora.
          </p>
        </Aviso>
        <div className="flex flex-wrap justify-end gap-3">
          <Boton variante="secundario" onClick={alCerrar}>
            Cancelar
          </Boton>
          <Boton disabled={!confirmado} cargando={restablecer.isPending} onClick={() => restablecer.mutate()}>
            Restablecer segundo factor
          </Boton>
        </div>
      </div>
    </Dialogo>
  )
}
