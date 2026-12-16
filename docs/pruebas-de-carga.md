# Pruebas de carga con k6

Evidencia del criterio 13 de la rúbrica. Las decisiones y los umbrales están en `specs/002-tramites-pagos-derivacion/research.md` (R-236), el criterio en `spec.md` (FR-332, FR-333 y SC-213) y la tarea es T519. Los scripts viven en `tools/carga/` y los resultados se guardan en `docs/evidencias/k6/`.

## Umbrales por escenario

| Escenario | Dónde se usa | p95 | p99 | Errores | Checks |
|-----------|--------------|-----|-----|---------|--------|
| `lectura_publica` | las tres pruebas | menor que 800 ms | menor que 1500 ms | menor que 1 % | sobre 99 % |
| `escritura_presentacion` | solo el estrés local | menor que 2500 ms | menor que 5000 ms | menor que 2 % | sobre 98 % |

La lectura pública es la portada, `GET /api/institucion/actual`, `GET /api/tramites` y `GET /api/tramites/{id}`. La escritura es presentar un trámite gratuito con PDF (crear el borrador, adjuntar y enviar). Si algún umbral no se cumple, k6 termina con código distinto de cero.

## Las tres pruebas

Todos los comandos se ejecutan **desde la raíz del repositorio**, porque el resumen se guarda en la ruta relativa `docs/evidencias/k6/`. Si `k6` no está en el `PATH`, use su ruta completa.

### (c) Prueba de humo

Un usuario virtual durante 20 segundos, solo lectura y sin credenciales. Sirve para comprobar que el script y la dirección funcionan antes de una prueba más pesada. Con Aspire arriba, contra el Worker local (`http://losandes.mpv.localhost:8787`):

```powershell
k6 run tools/carga/humo.js
```

Contra otra institución o dirección:

```powershell
k6 run -e MPV_K6_URL_BASE=https://<subdominio>.mesadepartesvirtual.win tools/carga/humo.js
```

### (a) Pesada y de estrés en local con Aspire

Sube los usuarios virtuales por **seis etapas** de 40 segundos hasta 60 (el 10, 20, 35, 55, 75 y 100 % del máximo, es decir 6, 12, 21, 33, 45 y 60), y baja a cero en 10 segundos. Dura unos 4 minutos y medio. Corren dos escenarios a la vez.

- `lectura_publica`: navegación sin sesión, con todos los usuarios de la etapa.
- `escritura_presentacion`: un cuarto de los usuarios (de 6 a 15) presenta un trámite gratuito con PDF. Crea borradores y expedientes reales en la base **local**.

Calibración para una laptop de 16 GB o menos. Aspire ya ocupa memoria con PostgreSQL, la API, el Worker y Vite, y cada usuario virtual de k6 usa pocos megabytes y los PDF pesan unos cientos de bytes, así que el límite real es la CPU, no la memoria. Cierre el navegador y el resto de programas pesados durante la prueba. Si la máquina se queda sin aire antes de tiempo, baje el máximo con `MPV_K6_MAX_USUARIOS=30` y vuelva a correr.

Solo lectura (sin cuenta), con Aspire arriba:

```powershell
k6 run tools/carga/local-estres.js
```

Con lectura y escritura, usando la cuenta de prueba del administrado. Defina las variables en la terminal, **sin escribirlas en un archivo del repositorio ni en la línea de `k6 run`**, para que la clave no quede en el historial del comando:

```powershell
$env:MPV_K6_DNI = Read-Host "DNI de la cuenta de prueba"
$env:MPV_K6_CLAVE = Read-Host "Clave de la cuenta de prueba"
# Solo si la cuenta tiene segundo factor, con la clave base32 de su aplicación autenticadora:
# $env:MPV_K6_TOTP = Read-Host "Clave base32 del segundo factor"
k6 run tools/carga/local-estres.js
Remove-Item Env:MPV_K6_DNI, Env:MPV_K6_CLAVE
```

Otras variables: `MPV_K6_MAX_USUARIOS` (60 por defecto), `MPV_K6_SEGUNDOS` (40 por etapa), `MPV_K6_TRAMITE` (trámite gratuito que se presenta, «Constancia de matrícula» por defecto) y `MPV_K6_URL_BASE`.

Por qué la escritura usa una sola sesión. El inicio de sesión tiene un límite de 10 por minuto por IP e institución, y k6 sale de una sola IP, así que cada usuario virtual no puede iniciar sesión por su cuenta sin recibir `429`. El script inicia sesión una vez y todos comparten la cookie. Es una limitación de la prueba y se debe tener presente al leer los resultados de escritura: un solo administrado crea todos los expedientes.

### (b) Moderada contra la demostración en Render

Solo lectura, **sin credenciales y sin escrituras**, con 2 usuarios virtuales y luego 5, durante 70 segundos. Antes de medir, el `setup` despierta el servicio pidiendo `/alive` hasta recibir `Healthy` (hasta 12 intentos de 5 segundos, porque Render gratuito se apaga tras 15 minutos sin solicitudes). Esas solicitudes de calentamiento no entran en los umbrales.

```powershell
k6 run `
  -e MPV_K6_URL_BASE=https://<subdominio>.mesadepartesvirtual.win `
  -e MPV_K6_URL_ALIVE=https://<servicio>.onrender.com/alive `
  tools/carga/demo-render.js
```

La dirección `/alive` es la del servicio de Render y no la del Worker, porque el Worker solo reenvía `/api/*`. Sin `MPV_K6_URL_ALIVE`, el calentamiento usa `<MPV_K6_URL_BASE>/api/institucion/actual`. Si `MPV_K6_URL_BASE` apunta a `localhost`, el script se detiene, para no confundirla con la prueba local.

**Si Cloudflare bloquea el tráfico de k6** (un desafío, un `Cf-Mitigated` o su página de bloqueo con 403, 429 o 503), el script **no lo evade**: cuenta los bloqueos, se detiene al quinto y el informe lo anota en sus notas. Un resultado con bloqueos no mide a la aplicación. Las opciones válidas son repetirla desde otra red o pedir a quien administra la zona de Cloudflare una regla que permita esta prueba. No se cambia el agente de usuario ni se rota la IP para saltarse la protección.

## Resultados

Cada ejecución escribe dos archivos en `docs/evidencias/k6/`, con la marca de tiempo en el nombre.

- `<prueba>-<fecha>.json` con los umbrales y su valor medido, las etapas, el punto de quiebre y las métricas principales. No incluye la sesión ni las opciones de k6.
- `<prueba>-<fecha>.html` con lo mismo en una página sencilla, sin scripts, hojas ni imágenes externas, que se abre sin conexión.

Los genera `handleSummary` con `tools/carga/lib/resumen.js`, código propio sin importar nada de internet. Sus pruebas corren con Node, sin k6 ni red:

```powershell
node --test "tools/carga/lib/*.prueba.js"
```

Para entregar la evidencia, comparta el `.html` y el `.json` de cada corrida (y diga si hubo bloqueos de Cloudflare). No hay credenciales en ninguno, pero revise el `.json` antes de subirlo.

## Cómo se interpretan los resultados

1. **Umbrales.** Cada fila del informe dice si se cumplió. Con la lectura pública, que p95 sea menor que 800 ms quiere decir que 95 de cada 100 solicitudes se resolvieron en menos de ese tiempo, y p99 menor que 1500 ms que casi todas, salvo una de cada cien. Los errores incluyen cualquier respuesta fuera de 200 a 399, también los `429` del limitador.
2. **Etapas y punto de quiebre.** En el estrés, cada solicitud lleva la etapa en que se hizo. El punto de quiebre es la **primera etapa en que se pierde un límite** (p95, p99 o errores), con los usuarios virtuales que había. Se informa uno por grupo, `lectura` y `escritura`. Un umbral que se cruza en una etapa alta no es un fallo de la prueba, es su resultado. El script igual termina con código distinto de cero para dejarlo a la vista.
3. **Latencia contra errores.** Si primero crece la latencia y luego aparecen errores, el sistema se satura de forma gradual y encola. Si aparecen errores sin que crezca la latencia, algo rechaza las solicitudes por regla (un límite, un tiempo de espera o un `429`).
4. **Lectura contra escritura.** Las escrituras tocan la base de datos, el almacenamiento cifrado y el contador de expedientes, por eso su umbral es más holgado y su punto de quiebre llega antes. Si la escritura quiebra y la lectura no, el cuello de botella está en la base de datos o en el contador, no en la API.
5. **Local contra la demostración.** El local mide la aplicación sin red y sin el borde de Cloudflare: da el límite de la API y la base. La demostración mide el camino real, incluidos Cloudflare, Render y Neon, con un servicio gratuito de poca CPU. No se comparan sus números entre sí.
6. **Los números de una laptop no son los de producción.** K6 y Aspire comparten la misma máquina y se pelean por la CPU. Un punto de quiebre bajo en la laptop puede deberse en parte al generador de carga.

## Cómo escala el sistema

Lo que sigue describe la arquitectura que ya está en `docs/despliegue-render.md` y en el código, y no promete números que no se hayan medido.

- **El Worker de Cloudflare no guarda estado** y se reparte por el borde de la red de Cloudflare. Sirve la aplicación web como archivos estáticos y reenvía `/api/*` a la API con el secreto de origen. No es el cuello de botella.
- **La API .NET no guarda estado de sesión en memoria.** La sesión, el bloqueo de cuenta y los códigos de verificación se cuentan en PostgreSQL, y hay un nivel distribuido de caché en Redis (Upstash). Por eso se puede escalar **en horizontal**, con más réplicas detrás del mismo servicio. En la entrega es una sola instancia gratuita de Render, que además se duerme tras 15 minutos sin tráfico.
- **Lo que no se reparte entre réplicas.** El limitador de solicitudes es el nativo de ASP.NET Core, en memoria de cada réplica (R-11), así que con N réplicas el límite efectivo es N veces mayor. Es una defensa en profundidad; los límites críticos para la seguridad están en PostgreSQL.
- **El punto que más pesa en la escritura es el contador de expedientes**, transaccional por institución y sin huecos (R-204). Dos presentaciones de la misma institución se ordenan ahí, por diseño. Por eso los adjuntos se suben **antes**, en el borrador, y la transacción final queda corta. El escalado horizontal de la API no acelera esta parte; sí la acelera una base de datos con más CPU.
- **La base es PostgreSQL en Neon.** Escala en vertical con más cómputo y en lectura con réplicas de solo lectura. Toda consulta filtra por la institución activa, así que los índices por institución son los que sostienen el catálogo.
- **La lectura pública es la más barata de escalar.** El catálogo del TUPA cambia poco y es el mismo para todos los visitantes de una institución. Es la candidata natural a una caché en el borde (Worker o CDN) si la prueba mostrara que lo necesita. No se implementó, porque esta enmienda no cambia el código de producción.

Si el estrés muestra un quiebre bajo, el orden de revisión recomendado es primero la CPU de la API y de la base, luego el contador de expedientes en la escritura, luego las conexiones a PostgreSQL y por último el limitador.

## Lo que no se pudo comprobar

Los scripts se ejecutaron el 15 de diciembre de 2026 (enmienda 37) y sus resultados están en `docs/evidencias/k6/`. Un límite: la escritura usa una sola sesión compartida, y k6, Aspire y Vite compartieron la CPU de una laptop de 7,8 GB, por lo que algunos picos de p99 por etapa (12 y 33 usuarios en lectura, 8 en escritura) se atribuyen al equipo y no a la aplicación. Al escribirlos, por decisión de la enmienda 34, solo se había comprobado su sintaxis con `node --check`. El generador del resumen, el cálculo TOTP y las etapas sí tienen pruebas con `node --test`, vistas en rojo antes de implementarlas (23 pruebas en verde). Si k6 rechaza alguna opción de una versión distinta de la instalada, o una etiqueta de métrica no aparece en el resumen, hay que ajustarlo a partir del primer resultado.
