/*
 * Configuración del segundo factor (T073, FR-021 a FR-023, pantallas 15 y 16 de T072). Paso 1: escanear el código QR (o
 * escribir la clave) y confirmar con un código de 6 dígitos. Paso 2: guardar los 10 códigos de recuperación, que se
 * muestran una sola vez.
 *
 * La clave se pide una sola vez: la consulta con `staleTime` infinito evita que el doble montaje del modo estricto de
 * React genere dos claves y deje en pantalla una que ya no sirve.
 */
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation, useQuery } from '@tanstack/react-query'
import { QRCodeSVG } from 'qrcode.react'
import { Fragment, useState, type ReactNode } from 'react'
import { useForm } from 'react-hook-form'
import { useNavigate } from 'react-router'
import { z } from 'zod'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { destinoTrasSesion } from '../../../api/sesion'
import { AnchoDePantalla, Aviso, Boton, CampoDeFormulario } from '../../../componentes'
import { agruparCodigo, copiarAlPortapapeles, normalizarCodigoDeAplicacion } from './codigos'

const esquema = z.object({
  codigo: z.string().transform(normalizarCodigoDeAplicacion).pipe(z.string().regex(/^[0-9]{6}$/, 'El código debe tener 6 dígitos.')),
})

const CLAVE_DE_LA_CONFIGURACION = ['cuenta', 'segundo-factor', 'configuracion'] as const

export interface PropiedadesDeLaConfiguracion {
  cliente?: typeof clienteDeApi
}

export function PantallaDeConfiguracionDelSegundoFactor({ cliente = clienteDeApi }: PropiedadesDeLaConfiguracion) {
  const [codigos, setCodigos] = useState<readonly string[] | null>(null)

  return codigos === null ? (
    <PasoDeEscanear cliente={cliente} alConfirmar={setCodigos} />
  ) : (
    <PasoDeCodigos cliente={cliente} codigos={codigos} />
  )
}

/** La clave sin espacios y en mayúsculas: la API la entrega ya agrupada con espacios (contrato, P061) y no debe agruparse otra vez tal cual. */
function claveSinEspacios(clave: string): string {
  return clave.replace(/\s+/g, '').toUpperCase()
}

/**
 * Emisor y cuenta con los que la aplicación autenticadora registrará esta cuenta, leídos de la etiqueta del URI `otpauth`
 * (`otpauth://totp/{emisor}:{correo}?…`, T148, FR-023). Devuelve `null` si el URI no tiene esa forma: nunca se inventa.
 */
function identificacionDeLaCuenta(uriOtpauth: string): { emisor: string; cuenta: string } | null {
  const coincidencia = /^otpauth:\/\/totp\/([^?]+)\?/.exec(uriOtpauth)
  if (coincidencia?.[1] === undefined) {
    return null
  }
  try {
    const etiqueta = decodeURIComponent(coincidencia[1])
    const separador = etiqueta.lastIndexOf(':')
    return separador > 0 && separador < etiqueta.length - 1
      ? { emisor: etiqueta.slice(0, separador), cuenta: etiqueta.slice(separador + 1) }
      : null
  } catch {
    return null
  }
}

/** Parte la clave en grupos de 4 caracteres (el último puede ser más corto si la clave no es múltiplo de 4). */
function claveEnGrupos(clave: string): string[] {
  const compacta = claveSinEspacios(clave)
  return compacta.match(/.{1,4}/g) ?? [compacta]
}

/** Un paso numerado de la configuración (RNF-31, regla 9): el número en un círculo y su título como encabezado de nivel 2. */
function Paso({ numero, titulo, children }: { numero: number; titulo: string; children: ReactNode }) {
  return (
    <li className="flex items-start gap-3.5">
      <span
        data-numero
        aria-hidden="true"
        className="flex size-[1.875rem] shrink-0 items-center justify-center rounded-full border-[1.5px] border-tinta-sepia text-[0.9375rem] font-semibold"
      >
        {numero}
      </span>
      <div className="flex min-w-0 flex-1 flex-col gap-2">
        <h2 className="font-titulo text-lg leading-snug">{titulo}</h2>
        {children}
      </div>
    </li>
  )
}

function PasoDeEscanear({ cliente, alConfirmar }: { cliente: typeof clienteDeApi; alConfirmar: (codigos: readonly string[]) => void }) {
  const configuracion = useQuery({
    queryKey: CLAVE_DE_LA_CONFIGURACION,
    queryFn: () => resolver(cliente.POST('/cuenta/segundo-factor')),
    staleTime: Infinity,
    refetchOnMount: false,
  })
  const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(esquema) })
  const confirmar = useMutation({
    mutationFn: (datos: z.output<typeof esquema>) =>
      resolver(cliente.POST('/cuenta/segundo-factor/confirmar', { body: { codigo: datos.codigo } })),
    onSuccess: (respuesta) => alConfirmar(respuesta.codigosRecuperacion),
  })
  const [claveCopiada, setClaveCopiada] = useState<boolean | null>(null)
  const datos = configuracion.data
  const cuentaEnLaAplicacion = datos === undefined ? null : identificacionDeLaCuenta(datos.uriOtpauth)

  return (
    // RNF-31 (reglas 1, 2 y 9, T419): desde 1024 px es una tarjeta de 35 rem con tres pasos numerados, el QR centrado y la clave en
    // una sola caja con «Copiar la clave» debajo; el botón mide su texto y va a la derecha.
    <AnchoDePantalla ancho="formulario" className="lg:rounded-tarjeta lg:border lg:border-filete lg:bg-pergamino lg:px-10 lg:py-9">
      <form noValidate onSubmit={handleSubmit((valores) => confirmar.mutate(valores))} className="flex flex-col gap-4 lg:gap-6">
        <p className="text-xs font-semibold tracking-[0.15em] text-tinta-tenue lg:hidden">PASO 1 DE 2 · APLICACIÓN AUTENTICADORA</p>
        <div className="flex flex-col gap-4 lg:gap-2">
          <h1 className="font-titulo text-2xl leading-snug lg:text-[1.375rem] lg:font-normal">Configure su verificación en dos pasos</h1>
          <p className="text-base leading-relaxed text-tinta-suave">
            Abra una aplicación autenticadora en su celular y escanee el código QR. Este paso es obligatorio para el personal de
            la institución y opcional para los administrados.
          </p>
        </div>

        <ol aria-label="Pasos para configurar la verificación en dos pasos" className="flex flex-col gap-5 lg:gap-6">
          <Paso numero={1} titulo="Abra una aplicación autenticadora">
            <p className="text-base text-tinta-suave">Use la que ya tenga en su celular o instale una desde su tienda de aplicaciones.</p>
          </Paso>
          <Paso numero={2} titulo="Escanee el código QR">
            {configuracion.isPending ? (
              <p role="status" aria-busy="true" className="flex min-h-40 items-center justify-center rounded-tarjeta bg-papel-viejo text-base">
                Generando su clave…
              </p>
            ) : null}
            {configuracion.isError ? (
              <Aviso tono="error">
                <p>{configuracion.error instanceof ErrorDeApi ? configuracion.error.message : 'No pudimos generar su clave. Revise su conexión y pulse «Reintentar».'}</p>
                <Boton type="button" variante="secundario" className="mt-2" onClick={() => void configuracion.refetch()}>
                  Reintentar
                </Boton>
              </Aviso>
            ) : null}
            {datos !== undefined ? (
              <div className="flex flex-col gap-3">
                <div className="flex justify-center">
                  <div
                    role="img"
                    aria-label="Código QR para la aplicación autenticadora"
                    className="shrink-0 rounded-tarjeta border border-borde-campo bg-papel-claro p-2"
                  >
                    <QRCodeSVG value={datos.uriOtpauth} size={150} marginSize={0} aria-hidden="true" bgColor="#fbf6ec" fgColor="#3b2a1a" />
                  </div>
                </div>
                <p className="text-base">¿No puede escanearlo? Escriba esta clave en la aplicación.</p>
                {/* Una sola caja con la clave en grupos de 4 (regla 9). En celular los grupos bajan de línea enteros. */}
                <div
                  role="group"
                  aria-label="Clave manual"
                  className="flex w-full flex-wrap justify-center gap-x-3 gap-y-1 rounded-control border border-filete bg-papel-claro px-3.5 py-3 font-mono text-base font-semibold"
                >
                  {claveEnGrupos(datos.claveManual).map((grupo, indice) => (
                    <Fragment key={indice}>
                      {indice > 0 ? ' ' : null}
                      <span className="whitespace-nowrap">{grupo}</span>
                    </Fragment>
                  ))}
                </div>
                <Boton
                  type="button"
                  variante="secundario"
                  className="self-start"
                  onClick={() => void copiarAlPortapapeles(claveSinEspacios(datos.claveManual)).then(setClaveCopiada)}
                >
                  Copiar la clave
                </Boton>
                {claveCopiada === false ? <p className="text-sm text-lacre">No se pudo copiar. Escríbala a mano.</p> : null}
                {cuentaEnLaAplicacion !== null ? (
                  <p className="text-sm leading-relaxed text-tinta-suave">
                    En su aplicación la cuenta aparecerá como «{cuentaEnLaAplicacion.emisor}» y con su correo ({cuentaEnLaAplicacion.cuenta}).
                    Así la distingue de otras cuentas. El DNI no se registra en la aplicación.
                  </p>
                ) : null}
              </div>
            ) : null}
          </Paso>
          <Paso numero={3} titulo="Escriba el código de 6 dígitos">
            {confirmar.error instanceof ErrorDeApi ? <Aviso tono="error">{confirmar.error.message}</Aviso> : null}
            <CampoDeFormulario
              etiqueta="Código de 6 dígitos de la aplicación"
              ayuda="Escriba el código que muestra la aplicación para confirmar que quedó vinculada."
              inputMode="numeric"
              autoComplete="one-time-code"
              maxLength={7}
              error={formState.errors.codigo?.message}
              {...register('codigo')}
            />
          </Paso>
        </ol>
        <div className="flex flex-col lg:flex-row lg:justify-end lg:border-t lg:border-filete lg:pt-6">
          <Boton type="submit" anchoCompleto cargando={confirmar.isPending} disabled={datos === undefined}>
            Confirmar y activar
          </Boton>
        </div>
      </form>
    </AnchoDePantalla>
  )
}

function PasoDeCodigos({ cliente, codigos }: { cliente: typeof clienteDeApi; codigos: readonly string[] }) {
  const navegar = useNavigate()
  const [guardados, setGuardados] = useState(false)
  const [copiados, setCopiados] = useState<boolean | null>(null)
  const continuar = useMutation({
    mutationFn: () => resolver(cliente.GET('/auth/sesion')),
    onSuccess: (sesion) => {
      void navegar(destinoTrasSesion(sesion))
    },
  })
  const agrupados = codigos.map(agruparCodigo)

  return (
    <div className="flex flex-col gap-4">
      <p className="text-xs font-semibold tracking-[0.15em] text-tinta-tenue">PASO 2 DE 2 · CÓDIGOS DE RECUPERACIÓN</p>
      <h1 className="font-titulo text-2xl leading-snug">Guarde sus códigos de recuperación</h1>
      <Aviso tono="nota">
        <p>
          <strong>Se muestran una sola vez.</strong> Al salir de esta pantalla no podrá volver a verlos. Cada código sirve una
          vez si pierde su aplicación.
        </p>
      </Aviso>
      <ul
        aria-label="Sus 10 códigos de recuperación"
        className="divide-y divide-papel-viejo rounded-tarjeta border border-tinta-tenue bg-papel-claro px-4 py-2"
      >
        {agrupados.map((codigo) => (
          <li key={codigo} className="whitespace-nowrap py-1.5 text-[1.0625rem] font-semibold tracking-[0.09em] tabular-nums">
            {codigo}
          </li>
        ))}
      </ul>
      <Boton type="button" variante="secundario" anchoCompleto onClick={() => void copiarAlPortapapeles(agrupados.join('\n')).then(setCopiados)}>
        Copiar los 10 códigos
      </Boton>
      {copiados === true ? (
        <p role="status" className="text-base font-semibold text-cuero-verde">
          Códigos copiados. Guárdelos en un lugar seguro.
        </p>
      ) : null}
      {copiados === false ? (
        <p role="status" className="text-base font-semibold text-lacre">
          No se pudo copiar. Selecciónelos y cópielos a mano.
        </p>
      ) : null}
      <label className="flex items-start gap-3 text-base">
        <input
          type="checkbox"
          checked={guardados}
          onChange={(evento) => setGuardados(evento.target.checked)}
          className="mt-0.5 size-6 shrink-0 accent-lacre focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
        />
        <span>Guardé mis códigos en un lugar seguro.</span>
      </label>
      {continuar.error instanceof ErrorDeApi ? <Aviso tono="error">{continuar.error.message}</Aviso> : null}
      <Boton type="button" anchoCompleto disabled={!guardados} cargando={continuar.isPending} onClick={() => continuar.mutate()}>
        Continuar
      </Boton>
      {!guardados ? <p className="text-center text-sm text-tinta-tenue">Marque la casilla para poder continuar.</p> : null}
    </div>
  )
}
