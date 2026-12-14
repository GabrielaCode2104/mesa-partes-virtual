/*
 * Pantalla 50: crear o editar un trámite (T233, FR-201 a FR-204, FR-260, FR-270, FR-271). Datos del trámite, requisitos (con la
 * condición «Se pide» para la carta poder del apoderado) y ruta sugerida. El editor advierte, sin bloquear, si un requisito
 * menciona el DNI. Al guardar con datos incompletos no llama a la API: dice qué corregir y mueve el foco al primer campo con error
 * (RNF-16). Sin horario de atención el trámite solo se puede guardar inactivo.
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type SyntheticEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, aplicarErroresDeCampo } from '../../../api/errores'
import {
  CLAVE_DE_LOS_TRAMITES_DE_ADMINISTRACION,
  CLAVE_DE_LOS_TRAMITES_PUBLICOS,
  useHorarioDeLaInstitucion,
  useTramiteAdmin,
  type TramiteAdmin,
  type TramiteEntrada,
} from '../../../api/tramites'
import { Aviso, Boton, CampoDeFormulario } from '../../../componentes'
import { RUTAS } from '../../../rutas/areas'
import type { RotuloDelCatalogo } from '../../comun/rotulo'
import { CLAVE_DE_LAS_AREAS } from '../PantallaDeAreas'
import { CabeceraDeSeccion, ErrorDeCarga, mensajeDe, SinSesion } from '../comunes'
import { mencionaElDni } from './mencionaElDni'
import type { EstadoDeLaListaDeTramites } from './PantallaDeTramites'

type Requisito = TramiteEntrada['requisitos'][number]
type Paso = TramiteEntrada['ruta'][number]

interface RequisitoEditable {
  texto: string
  obligatorio: boolean
  modalidad: Requisito['modalidad']
  nombreDocumento: string
  condicion: Requisito['condicion']
}

interface PasoEditable {
  areaId: string
  accion: Paso['accion']
}

interface Errores {
  nombre?: string
  descripcion?: string
  costo?: string
  plazo?: string
  area?: string
  requisitos?: string
  requisito?: Record<number, { texto?: string; documento?: string }>
  ruta?: string
  paso?: Record<number, string>
}

/** Campos que la API puede rechazar en un 422 `validacion` (T504) y el campo de la pantalla al que corresponde cada uno. */
const CAMPOS_DEL_SERVIDOR = ['nombre', 'descripcion', 'costo', 'plazoDiasHabiles', 'areaId'] as const
type CampoDelServidor = (typeof CAMPOS_DEL_SERVIDOR)[number]
const ID_DEL_CAMPO: Readonly<Record<CampoDelServidor, string>> = {
  nombre: 'campo-nombre',
  descripcion: 'campo-descripcion',
  costo: 'campo-costo',
  plazoDiasHabiles: 'campo-plazo',
  areaId: 'campo-area',
}

const CAMPO_DE_SELECCION =
  'min-h-11 rounded-control border-2 border-borde-campo bg-papel-claro px-2.5 py-2 font-texto text-campo text-tinta-sepia focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia'

const ACCIONES_DE_PASO: readonly { valor: Paso['accion']; etiqueta: string }[] = [
  { valor: 'revisar_requisitos', etiqueta: 'Revisar requisitos' },
  { valor: 'revisar_visto_bueno', etiqueta: 'Revisar y dar visto bueno' },
  { valor: 'aprobar_firmar', etiqueta: 'Aprobar y firmar' },
  { valor: 'notificar', etiqueta: 'Notificar' },
]

const REQUISITO_NUEVO: RequisitoEditable = { texto: '', obligatorio: true, modalidad: 'adjuntar', nombreDocumento: '', condicion: 'siempre' }
const PASO_NUEVO: PasoEditable = { areaId: '', accion: 'revisar_visto_bueno' }

function aEditable(tramite: TramiteAdmin | undefined): {
  nombre: string
  descripcion: string
  costo: string
  plazo: string
  areaId: string
  requisitos: RequisitoEditable[]
  ruta: PasoEditable[]
} {
  if (tramite === undefined) {
    return { nombre: '', descripcion: '', costo: '', plazo: '', areaId: '', requisitos: [{ ...REQUISITO_NUEVO }], ruta: [{ ...PASO_NUEVO }] }
  }
  return {
    nombre: tramite.nombre,
    descripcion: tramite.descripcion,
    costo: tramite.costo,
    plazo: String(tramite.plazoDiasHabiles),
    areaId: tramite.areaId,
    requisitos: tramite.requisitos.map((r) => ({
      texto: r.texto,
      obligatorio: r.obligatorio,
      modalidad: r.modalidad,
      nombreDocumento: r.nombreDocumento ?? '',
      condicion: r.condicion,
    })),
    ruta: tramite.ruta.map((p) => ({ areaId: p.areaId, accion: p.accion })),
  }
}

/** Costo con dos decimales a partir de lo escrito («15» → «15.00»); nulo si no es un monto válido. */
function normalizarCosto(texto: string): string | null {
  const limpio = texto.trim()
  if (!/^\d+(\.\d{1,2})?$/.test(limpio)) {
    return null
  }
  const [entero = '0', decimales = ''] = limpio.split('.')
  return `${entero}.${decimales.padEnd(2, '0')}`
}

export interface PropiedadesDelFormulario {
  cliente?: typeof clienteDeApi
  rotulo: RotuloDelCatalogo
  /** Si se indica, se edita ese trámite; si no, se crea uno nuevo. */
  tramiteId?: string
}

export function PantallaDeFormularioDeTramite({ cliente = clienteDeApi, rotulo, tramiteId }: PropiedadesDelFormulario) {
  const existente = useTramiteAdmin(tramiteId, cliente)

  if (tramiteId !== undefined && existente.isPending) {
    return (
      <p role="status" aria-busy="true" className="py-6 text-base">
        Cargando el trámite…
      </p>
    )
  }
  if (tramiteId !== undefined && existente.isError) {
    return (
      <>
        <SinSesion error={existente.error} />
        <ErrorDeCarga error={existente.error} alReintentar={() => void existente.refetch()} />
      </>
    )
  }
  return <Editor cliente={cliente} rotulo={rotulo} tramite={existente.data} />
}

function Editor({ cliente, rotulo, tramite }: { cliente: typeof clienteDeApi; rotulo: RotuloDelCatalogo; tramite: TramiteAdmin | undefined }) {
  const consultas = useQueryClient()
  const navegar = useNavigate()
  const inicial = aEditable(tramite)
  const [nombre, setNombre] = useState(inicial.nombre)
  const [descripcion, setDescripcion] = useState(inicial.descripcion)
  const [costo, setCosto] = useState(inicial.costo)
  const [plazo, setPlazo] = useState(inicial.plazo)
  const [areaId, setAreaId] = useState(inicial.areaId)
  const [activar, setActivar] = useState(false)
  const [requisitos, setRequisitos] = useState(inicial.requisitos)
  const [ruta, setRuta] = useState(inicial.ruta)
  const [errores, setErrores] = useState<Errores>({})
  const [erroresDelServidor, setErroresDelServidor] = useState<Partial<Record<CampoDelServidor, string>>>({})

  const areas = useQuery({ queryKey: CLAVE_DE_LAS_AREAS, queryFn: () => resolver(cliente.GET('/admin/areas')) })
  const horario = useHorarioDeLaInstitucion(cliente)
  const sinHorario = horario.isSuccess && horario.data.tramos.length === 0
  const areasActivas = (areas.data ?? []).filter((area) => area.activa)

  const guardar = useMutation({
    mutationFn: (cuerpo: TramiteEntrada) =>
      tramite === undefined
        ? resolver(cliente.POST('/admin/tramites', { body: cuerpo }))
        : resolver(cliente.PUT('/admin/tramites/{tramiteId}', { params: { path: { tramiteId: tramite.id } }, body: cuerpo })),
    onSuccess: async (respuesta) => {
      await consultas.invalidateQueries({ queryKey: CLAVE_DE_LOS_TRAMITES_DE_ADMINISTRACION })
      await consultas.invalidateQueries({ queryKey: CLAVE_DE_LOS_TRAMITES_PUBLICOS })
      // Regla única al guardar (RNF-27 b, enmienda 7): al crear o editar se vuelve a la lista, que muestra el mensaje de éxito y
      // la advertencia del DNI si la hay. Si el guardado falla no se navega: el formulario conserva lo escrito.
      const estado: EstadoDeLaListaDeTramites = {
        tramiteGuardado: respuesta.tramite.nombre,
        accion: tramite === undefined ? 'creado' : 'actualizado',
        requisitosQueMencionanElDni: respuesta.advertencias.flatMap((a) => (a.requisitoIndice === undefined ? [] : [a.requisitoIndice])),
      }
      void navegar(RUTAS.institucion.tramites, { state: estado })
    },
    // T504: un 422 con errores por campo marca cada campo con su mensaje y lleva el foco al primero.
    onError: (error) => {
      const delServidor: Partial<Record<CampoDelServidor, string>> = {}
      const hubo = aplicarErroresDeCampo<CampoDelServidor>(
        error,
        (campo, { message }, opciones) => {
          delServidor[campo] = message
          if (opciones?.shouldFocus === true) {
            document.getElementById(ID_DEL_CAMPO[campo])?.focus()
          }
        },
        CAMPOS_DEL_SERVIDOR,
      )
      setErroresDelServidor(hubo ? delServidor : {})
    },
  })

  function validar(): { errores: Errores; primerCampo: string | null; entrada: TramiteEntrada | null } {
    const nuevos: Errores = {}
    let primero: string | null = null
    const marcar = (id: string) => {
      primero ??= id
    }

    if (nombre.trim().length < 3 || nombre.trim().length > 150) {
      nuevos.nombre = 'El nombre debe tener entre 3 y 150 caracteres.'
      marcar('campo-nombre')
    }
    if (descripcion.trim().length === 0 || descripcion.trim().length > 1000) {
      nuevos.descripcion = 'Escriba una descripción de hasta 1000 caracteres.'
      marcar('campo-descripcion')
    }
    const costoNormalizado = normalizarCosto(costo)
    if (costoNormalizado === null) {
      nuevos.costo = 'Escriba el costo en soles con hasta dos decimales, por ejemplo 15.00.'
      marcar('campo-costo')
    }
    const dias = Number(plazo)
    if (!Number.isInteger(dias) || dias < 1) {
      nuevos.plazo = 'El plazo debe ser un número entero de días hábiles mayor que cero.'
      marcar('campo-plazo')
    }
    if (areaId === '') {
      nuevos.area = 'Elija el área responsable.'
      marcar('campo-area')
    }
    if (requisitos.length === 0) {
      nuevos.requisitos = 'Agregue al menos un requisito.'
      marcar('agregar-requisito')
    }
    requisitos.forEach((requisito, indice) => {
      const error: { texto?: string; documento?: string } = {}
      if (requisito.texto.trim().length === 0 || requisito.texto.trim().length > 300) {
        error.texto = 'Escriba el requisito, de hasta 300 caracteres.'
        marcar(`requisito-texto-${indice}`)
      }
      if (requisito.modalidad === 'adjuntar' && (requisito.nombreDocumento.trim().length === 0 || requisito.nombreDocumento.trim().length > 150)) {
        error.documento = 'Indique el documento que se debe adjuntar, de hasta 150 caracteres.'
        marcar(`requisito-documento-${indice}`)
      }
      if (error.texto !== undefined || error.documento !== undefined) {
        nuevos.requisito = { ...nuevos.requisito, [indice]: error }
      }
    })
    if (ruta.length === 0) {
      nuevos.ruta = 'Agregue al menos un paso a la ruta.'
      marcar('agregar-paso')
    }
    ruta.forEach((paso, indice) => {
      if (paso.areaId === '') {
        nuevos.paso = { ...nuevos.paso, [indice]: 'Elija el área del paso.' }
        marcar(`paso-area-${indice}`)
      }
    })

    if (primero !== null || costoNormalizado === null) {
      return { errores: nuevos, primerCampo: primero, entrada: null }
    }
    const entrada: TramiteEntrada = {
      nombre: nombre.trim(),
      descripcion: descripcion.trim(),
      costo: costoNormalizado,
      plazoDiasHabiles: dias,
      areaId,
      activo: activar && !sinHorario,
      requisitos: requisitos.map((r) => ({
        texto: r.texto.trim(),
        obligatorio: r.obligatorio,
        modalidad: r.modalidad,
        ...(r.modalidad === 'adjuntar' ? { nombreDocumento: r.nombreDocumento.trim() } : {}),
        condicion: r.condicion,
      })),
      ruta: ruta.map((p) => ({ areaId: p.areaId, accion: p.accion })),
    }
    return { errores: nuevos, primerCampo: null, entrada }
  }

  function enviar(evento: SyntheticEvent) {
    evento.preventDefault()
    guardar.reset()
    setErroresDelServidor({})
    const { errores: nuevos, primerCampo, entrada } = validar()
    setErrores(nuevos)
    if (entrada === null) {
      if (primerCampo !== null) {
        document.getElementById(primerCampo)?.focus()
      }
      return
    }
    guardar.mutate(entrada)
  }

  const errorDelServidor = guardar.error instanceof ErrorDeApi ? guardar.error : null
  const nombreRepetido = errorDelServidor?.codigo === 'tramite_duplicado'

  return (
    <div className="flex flex-col gap-5">
      <CabeceraDeSeccion
        titulo={tramite === undefined ? `Nuevo trámite del ${rotulo}` : `Editar el trámite «${tramite.nombre}»`}
        descripcion="Los cambios de costo, plazo y requisitos solo valen para los expedientes que se presenten después de guardar."
      />
      {guardar.isError && !nombreRepetido && Object.keys(erroresDelServidor).length === 0 ? <Aviso tono="error">{mensajeDe(guardar.error)}</Aviso> : null}
      {sinHorario ? (
        <Aviso tono="nota">
          <p>
            La institución no tiene horario de atención. No podrá activar este trámite hasta configurar el horario, porque los plazos
            se cuentan con él. Puede guardarlo ahora y activarlo después.
          </p>
          <Link to={RUTAS.institucion.horario} className="mt-2 inline-block min-h-11 py-2 text-lacre underline">
            Configurar el horario de atención
          </Link>
        </Aviso>
      ) : null}
      <form noValidate onSubmit={enviar} className="flex flex-col gap-4">
        <CampoDeFormulario
          id="campo-nombre"
          etiqueta="Nombre del trámite"
          maxLength={150}
          autoComplete="off"
          value={nombre}
          onChange={(evento) => setNombre(evento.target.value)}
          error={errores.nombre ?? erroresDelServidor.nombre ?? (nombreRepetido ? mensajeDe(guardar.error) : undefined)}
        />
        <CampoDeFormulario
          id="campo-descripcion"
          etiqueta="Descripción"
          maxLength={1000}
          autoComplete="off"
          value={descripcion}
          onChange={(evento) => setDescripcion(evento.target.value)}
          error={errores.descripcion ?? erroresDelServidor.descripcion}
        />
        {/* RNF-27: los campos de una misma fila se alinean por abajo, aunque solo uno tenga ayuda o error. */}
        <div data-testid="fila-costo-y-plazo" className="flex flex-wrap items-end gap-4">
          <CampoDeFormulario
            id="campo-costo"
            etiqueta="Costo (S/)"
            ayuda="Escriba 0 si es gratuito."
            inputMode="decimal"
            autoComplete="off"
            value={costo}
            onChange={(evento) => setCosto(evento.target.value)}
            error={errores.costo ?? erroresDelServidor.costo}
          />
          <CampoDeFormulario
            id="campo-plazo"
            etiqueta="Plazo (días hábiles)"
            ayuda="Se cuentan desde la presentación, o desde el pago si tiene costo."
            inputMode="numeric"
            autoComplete="off"
            value={plazo}
            onChange={(evento) => setPlazo(evento.target.value)}
            error={errores.plazo ?? erroresDelServidor.plazoDiasHabiles}
          />
        </div>
        <div className="flex flex-col gap-1.5">
          <label htmlFor="campo-area" className="font-texto text-base font-semibold text-tinta-sepia">
            Área responsable
          </label>
          <select
            id="campo-area"
            className={CAMPO_DE_SELECCION}
            value={areaId}
            aria-invalid={errores.area === undefined ? undefined : true}
            onChange={(evento) => setAreaId(evento.target.value)}
          >
            <option value="">Elija un área</option>
            {areasActivas.map((area) => (
              <option key={area.id} value={area.id}>
                {area.nombre}
              </option>
            ))}
          </select>
          {errores.area === undefined ? null : (
            <p role="alert" className="text-sm font-semibold text-lacre">
              {errores.area}
            </p>
          )}
        </div>

        <fieldset className="flex flex-col gap-3 rounded-tarjeta border border-filete p-3">
          <legend className="px-1 font-titulo text-lg font-bold">Requisitos</legend>
          {requisitos.map((requisito, indice) => {
            const numero = indice + 1
            const error = errores.requisito?.[indice]
            // Enmienda 6: cada requisito es un grupo con la leyenda «Requisito N»; las etiquetas no repiten el número.
            return (
              <fieldset key={indice} className="flex min-w-0 flex-col gap-2 rounded-control bg-papel-viejo p-3">
                <legend className="px-1 font-titulo text-base font-bold">{`Requisito ${numero}`}</legend>
                <CampoDeFormulario
                  id={`requisito-texto-${indice}`}
                  etiqueta="Descripción"
                  autoComplete="off"
                  value={requisito.texto}
                  onChange={(evento) => setRequisitos((actuales) => actuales.map((r, i) => (i === indice ? { ...r, texto: evento.target.value } : r)))}
                  error={error?.texto}
                />
                {mencionaElDni(requisito.texto) || mencionaElDni(requisito.nombreDocumento) ? (
                  <Aviso tono="nota">
                    Según el Decreto Legislativo 1246 no se debe exigir copia del DNI. Puede guardar igual, pero revise si de verdad necesita
                    este documento.
                  </Aviso>
                ) : null}
                <div className="flex flex-wrap items-end gap-3">
                  <div className="flex flex-col gap-1.5">
                    <label htmlFor={`requisito-modalidad-${indice}`} className="text-base font-semibold">
                      Cómo se cumple
                    </label>
                    <select
                      id={`requisito-modalidad-${indice}`}
                      className={CAMPO_DE_SELECCION}
                      value={requisito.modalidad}
                      onChange={(evento) =>
                        setRequisitos((actuales) =>
                          actuales.map((r, i) => (i === indice ? { ...r, modalidad: evento.target.value as Requisito['modalidad'] } : r)),
                        )
                      }
                    >
                      <option value="adjuntar">Adjuntando un documento</option>
                      <option value="declarar">Con una declaración</option>
                    </select>
                  </div>
                  <div className="flex flex-col gap-1.5">
                    <label htmlFor={`requisito-condicion-${indice}`} className="text-base font-semibold">
                      Cuándo se pide
                    </label>
                    <select
                      id={`requisito-condicion-${indice}`}
                      className={CAMPO_DE_SELECCION}
                      value={requisito.condicion}
                      onChange={(evento) =>
                        setRequisitos((actuales) =>
                          actuales.map((r, i) => (i === indice ? { ...r, condicion: evento.target.value as Requisito['condicion'] } : r)),
                        )
                      }
                    >
                      <option value="siempre">Siempre</option>
                      <option value="representante_no_padre_madre">Solo si presenta un apoderado</option>
                    </select>
                  </div>
                </div>
                {requisito.modalidad === 'adjuntar' ? (
                  <CampoDeFormulario
                    id={`requisito-documento-${indice}`}
                    etiqueta="Documento esperado"
                    autoComplete="off"
                    value={requisito.nombreDocumento}
                    onChange={(evento) =>
                      setRequisitos((actuales) => actuales.map((r, i) => (i === indice ? { ...r, nombreDocumento: evento.target.value } : r)))
                    }
                    error={error?.documento}
                  />
                ) : null}
                <label className="flex items-center gap-3 text-base">
                  <input
                    type="checkbox"
                    checked={requisito.obligatorio}
                    onChange={(evento) =>
                      setRequisitos((actuales) => actuales.map((r, i) => (i === indice ? { ...r, obligatorio: evento.target.checked } : r)))
                    }
                    className="size-5"
                  />
                  Es obligatorio
                </label>
                <Boton variante="secundario" className="self-start" onClick={() => setRequisitos((actuales) => actuales.filter((_r, i) => i !== indice))}>
                  <span className="sr-only">{`Quitar requisito ${numero}`}</span>
                  <span aria-hidden="true">Quitar</span>
                </Boton>
              </fieldset>
            )
          })}
          {errores.requisitos === undefined ? null : (
            <p role="alert" className="text-base font-semibold text-lacre">
              {errores.requisitos}
            </p>
          )}
          <Boton id="agregar-requisito" variante="secundario" className="self-start" onClick={() => setRequisitos((actuales) => [...actuales, { ...REQUISITO_NUEVO }])}>
            Agregar requisito
          </Boton>
        </fieldset>

        <fieldset className="flex flex-col gap-3 rounded-tarjeta border border-filete p-3">
          <legend className="px-1 font-titulo text-lg font-bold">Ruta sugerida</legend>
          {ruta.map((paso, indice) => {
            const numero = indice + 1
            return (
              <div key={indice} className="flex flex-wrap items-end gap-3 rounded-control bg-papel-viejo p-3">
                <div className="flex flex-col gap-1.5">
                  <label htmlFor={`paso-area-${indice}`} className="text-base font-semibold">
                    {`Área del paso ${numero}`}
                  </label>
                  <select
                    id={`paso-area-${indice}`}
                    className={CAMPO_DE_SELECCION}
                    value={paso.areaId}
                    aria-invalid={errores.paso?.[indice] === undefined ? undefined : true}
                    onChange={(evento) => setRuta((actuales) => actuales.map((p, i) => (i === indice ? { ...p, areaId: evento.target.value } : p)))}
                  >
                    <option value="">Elija un área</option>
                    {areasActivas.map((area) => (
                      <option key={area.id} value={area.id}>
                        {area.nombre}
                      </option>
                    ))}
                  </select>
                  {errores.paso?.[indice] === undefined ? null : (
                    <p role="alert" className="text-sm font-semibold text-lacre">
                      {errores.paso[indice]}
                    </p>
                  )}
                </div>
                <div className="flex flex-col gap-1.5">
                  <label htmlFor={`paso-accion-${indice}`} className="text-base font-semibold">
                    {`Acción del paso ${numero}`}
                  </label>
                  <select
                    id={`paso-accion-${indice}`}
                    className={CAMPO_DE_SELECCION}
                    value={paso.accion}
                    onChange={(evento) =>
                      setRuta((actuales) => actuales.map((p, i) => (i === indice ? { ...p, accion: evento.target.value as Paso['accion'] } : p)))
                    }
                  >
                    {ACCIONES_DE_PASO.map((accion) => (
                      <option key={accion.valor} value={accion.valor}>
                        {accion.etiqueta}
                      </option>
                    ))}
                  </select>
                </div>
                <Boton variante="secundario" onClick={() => setRuta((actuales) => actuales.filter((_p, i) => i !== indice))}>
                  <span className="sr-only">{`Quitar paso ${numero}`}</span>
                  <span aria-hidden="true">Quitar</span>
                </Boton>
              </div>
            )
          })}
          {errores.ruta === undefined ? null : (
            <p role="alert" className="text-base font-semibold text-lacre">
              {errores.ruta}
            </p>
          )}
          <Boton id="agregar-paso" variante="secundario" className="self-start" onClick={() => setRuta((actuales) => [...actuales, { ...PASO_NUEVO }])}>
            Agregar paso
          </Boton>
        </fieldset>

        {tramite === undefined ? (
          <label className="flex items-start gap-3 text-base leading-relaxed">
            <input
              type="checkbox"
              checked={activar && !sinHorario}
              disabled={sinHorario}
              onChange={(evento) => setActivar(evento.target.checked)}
              className="mt-1 size-5"
              aria-label="Activar al guardar"
            />
            <span>Activar al guardar. El trámite aparecerá en el catálogo público.</span>
          </label>
        ) : null}

        <div className="flex flex-wrap gap-2.5">
          <Boton type="submit" cargando={guardar.isPending}>
            {guardar.isPending ? 'Guardando…' : 'Guardar trámite'}
          </Boton>
          <Boton variante="secundario" asChild>
            <Link to={RUTAS.institucion.tramites}>Volver a la lista</Link>
          </Boton>
        </div>
      </form>
    </div>
  )
}
