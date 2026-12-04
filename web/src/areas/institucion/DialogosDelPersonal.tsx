/*
 * Diálogos de la lista de personal (T159, P076, FR-028, FR-029; pantalla 33 del lienzo, versión 27): cambiar el rol o el área de una
 * persona y darla de baja. Ambos piden una confirmación explícita (casilla que habilita el botón) y avisan de que se cierran las
 * sesiones de la persona y de que la acción queda en la auditoría. No ofrecen el rol de administrador de la institución.
 */
import { useMutation, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { clienteDeApi, resolver } from '../../api/cliente'
import type { components } from '../../api/esquema'
import { Aviso, Boton, Dialogo } from '../../componentes'
import { CampoDeSeleccion, CasillaDeConfirmacion, mensajeDe, ROLES } from './comunes'
import { CLAVE_DE_LAS_AREAS } from './PantallaDeAreas'

type Personal = components['schemas']['PersonalResumen']
type RolDePersonal = components['schemas']['RolPersonal']

/** Roles que se pueden asignar desde la lista: el de administrador de la institución no. */
const ROLES_ASIGNABLES: readonly RolDePersonal[] = ['mesa_partes', 'responsable_area', 'director']

const SIN_AREA_PARA_RESPONSABLE = 'El responsable de área debe tener un área asignada. Elija el área. No se cambió nada.'

interface PropiedadesDelDialogo {
  persona: Personal
  cliente: typeof clienteDeApi
  alCerrar: () => void
  /** Recibe el mensaje de éxito; la pantalla cierra el diálogo, lo muestra y vuelve a cargar la lista. */
  alTerminar: (mensaje: string) => void
}

/** Cambiar el rol o el área: `PUT /admin/personal/{usuarioId}`. Si cambia el rol, la API cierra las sesiones de la persona. */
export function DialogoDeCambioDelPersonal({ persona, cliente, alCerrar, alTerminar }: PropiedadesDelDialogo) {
  const [rol, setRol] = useState<RolDePersonal>(persona.rol)
  const [areaId, setAreaId] = useState(persona.areaId ?? '')
  const [confirmado, setConfirmado] = useState(false)
  const [errorLocal, setErrorLocal] = useState<string | null>(null)
  const areas = useQuery({ queryKey: CLAVE_DE_LAS_AREAS, queryFn: () => resolver(cliente.GET('/admin/areas')) })
  const areasActivas = (areas.data ?? []).filter((area) => area.activa)

  const cambioElRol = rol !== persona.rol
  const hayCambios = cambioElRol || areaId !== (persona.areaId ?? '')

  const modificar = useMutation({
    mutationFn: () => resolver(cliente.PUT('/admin/personal/{usuarioId}', { params: { path: { usuarioId: persona.usuarioId } }, body: { rol, ...(areaId === '' ? {} : { areaId }) } })),
    onSuccess: () => {
      alTerminar(
        cambioElRol
          ? `Rol y área de ${persona.nombres} actualizados. Sus sesiones abiertas se cerraron. Deberá iniciar sesión de nuevo. La acción quedó registrada en la auditoría.`
          : `Área de ${persona.nombres} actualizada. Sus sesiones siguen abiertas. La acción quedó registrada en la auditoría.`,
      )
    },
  })

  function guardar() {
    // El responsable de área exige un área: se valida antes de enviar (la API también lo rechaza con `validacion`).
    if (rol === 'responsable_area' && areaId === '') {
      setErrorLocal(SIN_AREA_PARA_RESPONSABLE)
      return
    }
    setErrorLocal(null)
    modificar.mutate()
  }

  const mensaje = errorLocal ?? (modificar.error === null ? null : mensajeDe(modificar.error))

  return (
    <Dialogo titulo={`Cambiar el rol o el área de ${persona.nombres}`} alCerrar={alCerrar}>
      <div className="flex flex-col gap-4">
        <p className="text-base leading-relaxed">
          Hoy es {ROLES[persona.rol]}
          {persona.areaNombre === undefined ? ' sin área' : ` en el área ${persona.areaNombre}`}. Elija el rol y el área nuevos. Puede cambiar
          solo uno de los dos.
        </p>
        {mensaje !== null ? <Aviso tono="error">{mensaje}</Aviso> : null}
        <CampoDeSeleccion etiqueta="Rol" value={rol} onChange={(evento) => setRol(evento.target.value as RolDePersonal)}>
          {ROLES_ASIGNABLES.map((codigo) => (
            <option key={codigo} value={codigo}>
              {ROLES[codigo]}
            </option>
          ))}
        </CampoDeSeleccion>
        <CampoDeSeleccion etiqueta="Área" value={areaId} onChange={(evento) => setAreaId(evento.target.value)}>
          <option value="">Sin área</option>
          {areasActivas.map((area) => (
            <option key={area.id} value={area.id}>
              {area.nombre}
            </option>
          ))}
        </CampoDeSeleccion>
        <Aviso tono="nota">
          <p>
            <strong>Si cambia el rol, se cierran las sesiones abiertas de la persona</strong> y deberá iniciar sesión de nuevo con el rol
            nuevo. Si cambia solo el área, sus sesiones siguen abiertas.
          </p>
        </Aviso>
        <CasillaDeConfirmacion marcada={confirmado} alCambiar={setConfirmado}>
          Confirmo que deseo cambiar el rol o el área de esta persona.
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
          <Boton disabled={!confirmado || !hayCambios} cargando={modificar.isPending} onClick={guardar}>
            Guardar cambios
          </Boton>
        </div>
      </div>
    </Dialogo>
  )
}

/** Dar de baja: `POST /admin/personal/{usuarioId}/baja`. Conserva el historial y la casilla; la API cierra todas las sesiones. */
export function DialogoDeBajaDelPersonal({ persona, cliente, alCerrar, alTerminar }: PropiedadesDelDialogo) {
  const [confirmado, setConfirmado] = useState(false)
  const baja = useMutation({
    mutationFn: () => resolver(cliente.POST('/admin/personal/{usuarioId}/baja', { params: { path: { usuarioId: persona.usuarioId } } })),
    onSuccess: () => {
      alTerminar(`${persona.nombres} fue dada de baja. Sus sesiones se cerraron y su historial se conserva. La acción quedó registrada en la auditoría.`)
    },
  })

  return (
    <Dialogo titulo={`Dar de baja a ${persona.nombres}`} alCerrar={alCerrar}>
      <div className="flex flex-col gap-4">
        <p className="text-base leading-relaxed">
          Va a dar de baja a esta persona ({ROLES[persona.rol]}). Ya no podrá iniciar sesión como personal. Su historial se conserva y, si
          tiene casilla como administrado, la conserva y sigue entrando como administrado.
        </p>
        {baja.error !== null ? <Aviso tono="error">{mensajeDe(baja.error)}</Aviso> : null}
        <Aviso tono="nota">
          <p>
            <strong>Se cierran todas sus sesiones abiertas en este momento.</strong> Esta acción no se puede deshacer desde el panel.
          </p>
        </Aviso>
        <CasillaDeConfirmacion marcada={confirmado} alCambiar={setConfirmado}>
          Confirmo que deseo dar de baja a esta persona.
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
          <Boton disabled={!confirmado} cargando={baja.isPending} onClick={() => baja.mutate()}>
            Dar de baja
          </Boton>
        </div>
      </div>
    </Dialogo>
  )
}
