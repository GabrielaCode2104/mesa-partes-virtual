/*
 * Código TOTP de 6 dígitos (RFC 6238, SHA-1, periodo de 30 segundos) para que k6 inicie sesión con una cuenta que tiene segundo
 * factor (T519). Es puro: la función de firma llega por parámetro, porque en k6 sale de `k6/crypto` y en las pruebas de node:crypto.
 * La clave base32 de la cuenta de prueba llega por una variable de entorno y no se imprime.
 */

const ALFABETO = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'

/** Decodifica base32 (RFC 4648), ignorando espacios, relleno y mayúsculas. */
export function base32ABytes(texto) {
  const limpio = texto.replace(/[\s=]/g, '').toUpperCase()
  let bits = ''
  for (const caracter of limpio) {
    const valor = ALFABETO.indexOf(caracter)
    if (valor < 0) {
      throw new Error('La clave del segundo factor no está en base32.')
    }
    bits += valor.toString(2).padStart(5, '0')
  }
  const bytes = []
  for (let i = 0; i + 8 <= bits.length; i += 8) {
    bytes.push(Number.parseInt(bits.slice(i, i + 8), 2))
  }
  return Uint8Array.from(bytes)
}

/**
 * El código vigente en `ahoraMs`. `hmacSha1(claveBytes, mensajeBytes)` devuelve la firma de 20 bytes como Uint8Array.
 */
export function codigoTotp(claveBase32, ahoraMs, hmacSha1) {
  const contador = new Uint8Array(8)
  let paso = Math.floor(ahoraMs / 1000 / 30)
  for (let i = 7; i >= 0; i--) {
    contador[i] = paso % 256
    paso = Math.floor(paso / 256)
  }
  const firma = hmacSha1(base32ABytes(claveBase32), contador)
  const desplazamiento = firma[firma.length - 1] & 0x0f
  const numero =
    (((firma[desplazamiento] & 0x7f) << 24) | (firma[desplazamiento + 1] << 16) | (firma[desplazamiento + 2] << 8) | firma[desplazamiento + 3]) %
    1_000_000
  return String(numero).padStart(6, '0')
}
