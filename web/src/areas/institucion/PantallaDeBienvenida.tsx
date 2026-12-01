/*
 * Pantalla 35: bienvenida del personal sin pantalla propia (T169, escenario 16). Mesa de partes, responsable de área y director
 * reciben aquí un saludo con su nombre, su rol y su área, y la explicación de que su bandeja de trámites llega con el módulo 2.
 * No muestra el menú del administrador. Mi cuenta y Cerrar sesión están a mano: «Cerrar sesión» ya está en el encabezado del
 * diseño de escritorio de la institución. El administrador de la institución que llega aquí vuelve al panel.
 */
import { Link, Navigate } from 'react-router'
import type { clienteDeApi } from '../../api/cliente'
import { Boton } from '../../componentes'
import { RUTAS } from '../../rutas/areas'
import { ErrorDeCarga, ROLES, SinSesion } from './comunes'
import { useCuentaDelPersonal } from './GuardiaDelPanel'

/** Lo que recibirá cada rol en su bandeja del módulo 2. */
const QUE_RECIBIRA: Readonly<Record<string, string>> = {
  mesa_partes: 'Aquí recibirá los trámites que presenten los administrados para registrarlos y derivarlos al área que corresponda.',
  responsable_area: 'Aquí recibirá los trámites que le deriven a su área para atenderlos dentro del plazo.',
  director: 'Aquí recibirá los trámites que requieran su decisión o su firma.',
}

export interface PropiedadesDeLaBienvenida {
  cliente?: typeof clienteDeApi
}

export function PantallaDeBienvenida({ cliente }: PropiedadesDeLaBienvenida) {
  const cuenta = useCuentaDelPersonal(cliente)
  if (cuenta.isError) {
    return (
      <>
        <SinSesion error={cuenta.error} />
        <ErrorDeCarga error={cuenta.error} alReintentar={() => void cuenta.refetch()} />
      </>
    )
  }
  if (cuenta.data === undefined) {
    return (
      <p role="status" aria-busy="true" className="py-6 text-base">
        Cargando…
      </p>
    )
  }
  const rol = cuenta.data.roles[0]
  if (rol === 'administrador_institucion') {
    return <Navigate to={RUTAS.institucion.inicio} replace />
  }

  return (
    <div className="mx-auto flex max-w-2xl flex-col gap-5 py-8">
      <p className="text-xs font-semibold tracking-[0.15em] text-tinta-tenue">BIENVENIDA</p>
      <h1 className="font-titulo text-3xl leading-snug">Hola, {cuenta.data.nombres}</h1>
      <dl className="grid grid-cols-[max-content_1fr] gap-x-5 gap-y-2 rounded-tarjeta border border-filete bg-papel-claro px-5 py-4 text-base">
        <dt className="text-tinta-suave">Rol</dt>
        <dd className="font-semibold">{rol === undefined ? '—' : ROLES[rol]}</dd>
        <dt className="text-tinta-suave">Área</dt>
        <dd className="font-semibold">{cuenta.data.areaNombre ?? 'Sin área'}</dd>
      </dl>
      <p className="text-lg leading-relaxed">{(rol !== undefined && QUE_RECIBIRA[rol]) || 'Aquí recibirá los trámites que le correspondan.'}</p>
      <p className="text-base leading-relaxed text-tinta-suave">
        Esa bandeja todavía no está disponible: llegará con el módulo de trámites. Mientras tanto su cuenta ya está activa y protegida
        con la verificación en dos pasos. Aquí solo puede revisar sus datos y cerrar la sesión.
      </p>
      <div className="flex flex-wrap gap-3 pt-1">
        <Boton asChild>
          <Link to={RUTAS.administrado.cuenta}>Mi cuenta</Link>
        </Boton>
      </div>
    </div>
  )
}
