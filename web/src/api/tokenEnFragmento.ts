/*
 * Token en el fragmento de la URL (T070, RNF-12). Los enlaces de invitación y de restablecimiento de contraseña llevan
 * el token de un solo uso después del `#` (`/invitacion#token=...`): el navegador no envía el fragmento al servidor ni
 * a Cloudflare, ni lo incluye en el encabezado Referer. La interfaz lo lee, lo borra de la barra de direcciones con
 * `history.replaceState` y lo envía únicamente en el cuerpo de la solicitud. Nunca se guarda: ni en localStorage, ni en
 * cookies, ni en la ruta o la consulta de una solicitud. Lo que sigue en este archivo no guarda nada. La única excepción es la
 * invitación de personal para una cuenta que ya existe (T160, P076): `invitacionPendiente.ts` la deja en `sessionStorage`,
 * hasta 30 minutos, para volver a la activación tras iniciar sesión.
 */
import { useState } from 'react'

/** Longitud máxima aceptada; un valor más largo se descarta (no es un token de la API). */
const LONGITUD_MAXIMA = 1024

/** Lo mínimo de `window` que usa el ayudante; las pruebas pasan un doble. */
export interface EntornoDelNavegador {
  location: Pick<Location, 'hash' | 'pathname' | 'search'>
  history: Pick<History, 'replaceState' | 'state'>
}

/**
 * Lee el parámetro `token` del fragmento y, si lo hay, borra el fragmento de la barra de direcciones sin recargar y sin
 * agregar una entrada al historial. Devuelve `null` si no hay token o no es válido. Una segunda llamada devuelve `null`:
 * el token se entrega una sola vez.
 */
export function leerTokenDelFragmento(entorno: EntornoDelNavegador = window): string | null {
  const fragmento = entorno.location.hash.replace(/^#/, '')
  if (fragmento === '') {
    return null
  }

  const parametros = new URLSearchParams(fragmento)
  if (!parametros.has('token')) {
    return null
  }

  const token = parametros.get('token')
  // Se borra siempre que haya un parámetro `token`, sea válido o no, para que no quede a la vista ni en el historial.
  entorno.history.replaceState(entorno.history.state, '', `${entorno.location.pathname}${entorno.location.search}`)

  if (token === null || token === '' || token.length > LONGITUD_MAXIMA) {
    return null
  }
  return token
}

/**
 * Hook que lee el token del fragmento una sola vez al montar el componente y lo conserva solo en memoria. En modo
 * estricto de React el inicializador se ejecuta dos veces; se conserva el resultado de la primera, que es la que lee el
 * token (la segunda ya no lo encuentra).
 */
export function useTokenDelFragmento(): string | null {
  const [token] = useState<string | null>(() => leerTokenDelFragmento())
  return token
}
