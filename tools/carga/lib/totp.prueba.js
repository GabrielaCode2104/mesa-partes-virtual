/*
 * Pruebas del cálculo TOTP de los scripts de k6 (T519). Se corren con `node --test tools/carga/lib/` (sin k6). Los vectores son los
 * del RFC 6238 con SHA-1, los mismos que ya validan el cálculo de las pruebas de Playwright (T285).
 */
import assert from 'node:assert/strict'
import { createHmac } from 'node:crypto'
import { test } from 'node:test'
import { base32ABytes, codigoTotp } from './totp.js'

/** La función de firma que en k6 sale de `k6/crypto`, aquí con node:crypto. */
const hmacSha1 = (clave, mensaje) => new Uint8Array(createHmac('sha1', Buffer.from(clave)).update(Buffer.from(mensaje)).digest())

// «12345678901234567890» en base32.
const CLAVE_DEL_RFC = 'GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ'

test('decodifica base32 con espacios, minúsculas y relleno', () => {
  assert.deepEqual([...base32ABytes('gezd gnbv=')], [...Buffer.from('12345')])
})

test('una clave que no es base32 se rechaza', () => {
  assert.throws(() => base32ABytes('NO-ES-BASE32!'), /base32/)
})

test('vector del RFC 6238 a los 59 segundos', () => {
  assert.equal(codigoTotp(CLAVE_DEL_RFC, 59_000, hmacSha1), '287082')
})

test('vector del RFC 6238 a los 1111111109 segundos', () => {
  assert.equal(codigoTotp(CLAVE_DEL_RFC, 1_111_111_109_000, hmacSha1), '081804')
})

test('el código siempre tiene seis dígitos', () => {
  for (let segundo = 0; segundo < 3000; segundo += 30) {
    assert.match(codigoTotp(CLAVE_DEL_RFC, segundo * 1000, hmacSha1), /^\d{6}$/)
  }
})
