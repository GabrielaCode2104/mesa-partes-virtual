# Escalabilidad, rendimiento y disponibilidad

Documento para los criterios 8, 9 y 11 de la rúbrica. Describe **solo lo que existe en el código del repositorio** y, en una sección aparte, lo que es una propuesta futura. Cada afirmación de la parte implementada cita el archivo donde se verifica. Las mediciones están en `docs/evidencias/resumen-de-pruebas.md`.

## 1. Lo implementado

### 1.1 Frontend servido desde el borde

La aplicación de React se compila a archivos estáticos en `web/dist`. El Worker de Cloudflare (`web/worker/src/index.ts`, configuración en `web/worker/wrangler.toml`) los entrega con el servicio de activos de Cloudflare, que corre en su red de distribución. La API no sirve ningún archivo de la interfaz. Cualquier ruta desconocida devuelve `index.html`, porque la aplicación es de una sola página. El Worker agrega los encabezados de seguridad, entre ellos la política de contenido, y reenvía las solicitudes de `/api/*` al servicio de Render con un secreto de origen. La API rechaza con `403` lo que no traiga ese secreto.

Los logotipos de las instituciones se sirven desde un bucket público de R2 con dominio propio, así que tampoco pasan por la API.

### 1.2 API sin estado propio

La API no guarda estado de la conversación en la memoria del proceso para decidir quién es el usuario.

- La sesión es una cookie con identificador y secreto. La sesión vive en la base de datos y se consulta con caché (`src/MesaPartes.Application/Autenticacion/Sesiones.cs`). Cualquier instancia puede validarla.
- Los documentos y logotipos van a R2 (`Documentos__R2__*` y `Logotipos__R2__*`) y no al disco del contenedor.
- La institución se resuelve en cada solicitud a partir del subdominio que reenvía el Worker.
- La configuración llega por variables de entorno y la imagen (`src/MesaPartes.Api/Dockerfile`) no contiene secretos.

Dos excepciones honestas. Los límites de tasa de `AddRateLimiter` (`src/MesaPartes.Api/Configuracion/LimitacionConfiguracion.cs`) se cuentan en memoria de cada instancia. Y el código no configura un almacén compartido para las claves de Data Protection (no hay llamada a `AddDataProtection`), de modo que esas claves son las propias de cada contenedor. La falta 15 de la enmienda 32 en `spec.md` lo registra como causa posible de cierres de sesión con el servicio gratuito de Render. Hoy el sistema se despliega con **una sola instancia** y estas dos cosas no se han ejercitado con varias.

### 1.3 Trabajos en segundo plano con Hangfire

`src/MesaPartes.Infrastructure/TareasEnSegundoPlano/HangfireConfiguracion.cs` registra Hangfire con almacenamiento en PostgreSQL, en su propio esquema y con un rol de base de datos propio (`mpv_hangfire`). El servidor corre dentro del proceso de la API con 2 trabajadores y sondeo cada segundo. Hay dos trabajos recurrentes que se registran al arrancar.

- `BarridoDeMensajesJob`, cada 5 minutos, reprograma los mensajes pendientes de la bandeja de salida (correo y SMS).
- `LimpiezaDeRegistrosJob`, cada hora al minuto 15, elimina los registros pendientes vencidos y los códigos de verificación vencidos, recorriendo cada institución con su contexto.

La bandeja de salida permite que un fallo de Resend deje el aviso como fallido y se reintente sin bloquear la solicitud del usuario. Hangfire guarda las colas en la base, pero su comportamiento con varias instancias no se ha probado. Por eso Hangfire usa la conexión directa de Neon, ya que el pooler en modo de transacción no conserva sus bloqueos (research.md del módulo 1).

### 1.4 Caché con HybridCache y Redis

`src/MesaPartes.Infrastructure/Cache/CacheConfiguracion.cs` configura HybridCache con dos niveles. El primero es la memoria del proceso y el segundo es Redis (Upstash en producción, un contenedor en local). Detalles verificables.

- Las claves llevan un prefijo por entorno (`mpv:{entorno}:`) y siempre un ámbito de institución (`inst:{id}:`) o de plataforma (`plat:`), para que una institución nunca lea la entrada de otra.
- Cada entrada tiene un tamaño máximo de 64 KB.
- Redis está configurado para **degradar** y no fallar. Si no responde, la conexión no aborta y tiene un tiempo de espera de 500 ms. Sin cadena de Redis queda solo el nivel de memoria.
- HybridCache evita que varias solicitudes simultáneas recalculen la misma entrada.
- Se cachean la sesión validada, la identidad de la institución resuelta por subdominio y el calendario institucional.

### 1.5 Índices

Las configuraciones de EF Core (`src/MesaPartes.Infrastructure/Persistencia/Configuraciones/`) y las de las carpetas de expedientes, trámites, pagos y firmas declaran **69 índices con nombre**. Todos empiezan por la institución cuando el dato es de una institución. Cubren los accesos habituales, como los expedientes por institución, estado, área y vencimiento (`ix_expedientes_institucion_area_estado`, `ix_expedientes_bandeja_estado_area_vence`), los movimientos por área de origen y de destino, la auditoría por institución y fecha, la bandeja de salida por estado y los códigos y sesiones por su vencimiento o estado. Otros garantizan unicidad, como el número de expediente por institución y año o la referencia de pago por institución. Dos son de un tipo especial. Los datos personales como el DNI y el correo se guardan cifrados, así que la búsqueda exacta y la unicidad por institución usan **índices ciegos HMAC** (`dni_idx`, `correo_idx`), que calcula `InterceptorDeIndicesCiegos`. Las migraciones están en `Persistencia/Migraciones/`.

### 1.6 Aislamiento por institución con RLS

El aislamiento entre instituciones no depende solo de que el código recuerde filtrar.

- Toda consulta del código filtra por la institución activa.
- Además, PostgreSQL tiene seguridad por filas habilitada y forzada en las tablas con datos de institución (`src/MesaPartes.Infrastructure/Persistencia/AyudaRls.cs`, con variantes para tablas de solo inserción, de institución opcional, por usuario y por rol).
- `InterceptorDeConexion` fija `app.institucion_id` y `app.contexto` en cada conexión con `set_config` y parámetros. Sin institución, la base no devuelve filas.
- El interceptor prohíbe `No Reset On Close` en la cadena de conexión, para que las variables no se filtren a otra solicitud al reutilizar la conexión.
- Tres roles de base de datos separados (`mpv_app`, `mpv_cifrado`, `mpv_hangfire`) limitan lo que cada parte del sistema puede hacer. Solo `mpv_cifrado` lee las claves de cada institución.

### 1.7 Uso de pooling en la base

La API usa el agrupamiento de conexiones que trae Npgsql. `InfraestructuraConfiguracion` registra un `NpgsqlDataSource` único por proceso y el contexto de EF Core usa la cadena de la aplicación. Las conexiones se abren por solicitud y se devuelven al grupo. En producción la cadena es la **directa** de Neon (sin el pooler de Neon) y con `SSL Mode=VerifyFull`. La decisión se tomó porque el pooler en modo transacción no conserva las variables de sesión de las que depende RLS. El contexto de claves usa una fábrica de contextos con pool de instancias (`AddPooledDbContextFactory`).

### 1.8 Defensa ante exceso de solicitudes

La API limita por minuto el inicio de sesión, el registro, la recuperación, los códigos, la búsqueda de administrados, las notificaciones de pago y la reconsulta de pago, y responde `429`. Es una protección y no un mecanismo de escalado.

## 2. Qué se midió

Las pruebas k6 de `docs/evidencias/k6/` miden humo local, estrés local con 60 usuarios virtuales con lectura y escritura, y la demostración en Render con lectura. Los números y sus límites están en `docs/evidencias/resumen-de-pruebas.md`. Son mediciones de un solo equipo de 7,8 GB que además ejecutaba el stack, así que **no demuestran** una capacidad de producción, solo que el sistema cumple los umbrales fijados en ese entorno.

## 3. Propuestas futuras (NO implementadas)

Lo siguiente es una propuesta de evolución. **Nada de esta sección existe hoy en el código ni en la infraestructura.**

- **Escalado horizontal de la API.** Ejecutar varias instancias detrás de un balanceador. Antes habría que mover los límites de tasa a un almacén compartido, persistir las claves de Data Protection fuera del contenedor y probar Hangfire con varios servidores. Hoy hay una sola instancia.
- **Servidor de trabajos separado.** Sacar Hangfire del proceso de la API a un servicio propio, para escalar los trabajos sin escalar las solicitudes web.
- **Réplicas de lectura.** Dirigir la bandeja, los listados y los reportes a una réplica de PostgreSQL. Exigiría revisar RLS y las variables de sesión en las réplicas.
- **Particionado de tablas grandes.** Particionar por institución o por fecha las tablas de crecimiento continuo, como expedientes, movimientos y auditoría.
- **Pooler de conexiones.** Usar un pooler en modo de sesión, o uno de transacción adaptado, cuando haya muchas instancias y la cantidad de conexiones directas se vuelva el límite.
- **Caché de lecturas públicas en el borde.** Cachear en Cloudflare el catálogo público del TUPA con invalidación por institución.
- **Archivado de expedientes antiguos.** Mover a almacenamiento frío los expedientes cerrados hace tiempo.
- **Observabilidad de producción.** Métricas y alertas de latencia y errores por institución, más allá de la salud en `/alive` y los registros de Render.
