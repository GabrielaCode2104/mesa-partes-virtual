# 2. Componentes de la API por capas

Fuentes: sección «Estructura del proyecto» y «Reglas de capas que se verifican con NetArchTest» de [plan.md](../../specs/001-instituciones-auth-casilla/plan.md), y las referencias reales entre los proyectos de `src/` (`*.csproj`).

```mermaid
flowchart TB
    subgraph API["MesaPartes.Api - solo expone endpoints"]
        direction TB
        CTRL["Controladores<br/>Registro, Autenticacion, Cuenta, Casilla, Instituciones,<br/>PlataformaInstituciones, Administracion, AdministracionPersonal,<br/>Invitaciones, Auditoria"]
        MW["Middleware<br/>ResolucionDeInstitucion, ProteccionCsrf, ManejoDeErrores (RFC 9457)"]
        CFG["Configuracion<br/>Cookies y autenticacion, limitacion de solicitudes,<br/>autorizacion por rol, composicion de dependencias"]
    end

    subgraph APP["MesaPartes.Application - casos de uso y puertos"]
        direction TB
        CU["Casos de uso<br/>Registro, Autenticacion, Cuenta, Casilla, Instituciones,<br/>Administracion, Codigos, Auditoria, Mensajeria<br/>(validadores con FluentValidation)"]
        PUERTOS["Puertos (interfaces)<br/>IContextoDeInstitucion, IResolutorDeInstitucion, IProtectorDeDatos,<br/>IBovedaDeClaves, IEnviadorDeCorreo, IEnviadorDeSms, IBandejaDeSalida,<br/>IAlmacenDeLogotipos, ICalendarioInstitucional, ICacheDeInstitucion"]
    end

    subgraph DOM["MesaPartes.Domain - sin dependencias"]
        direction TB
        REGLAS["Reglas y entidades<br/>Instituciones (subdominio, identidad visual), Identidad,<br/>Configuracion (areas, horario, dias inhabiles), Invitaciones,<br/>Legal, Seguridad, Verificacion, Auditoria, Compartido"]
    end

    subgraph INF["MesaPartes.Infrastructure - adaptadores"]
        direction TB
        PERS["Persistencia<br/>DbContext EF Core, migraciones, InterceptorDeConexion (RLS),<br/>auditoria, calendario institucional"]
        IDEN["Identidad<br/>Almacen de usuarios de Identity, servicios de registro,<br/>autenticacion, cuenta, invitaciones y segundo factor"]
        CIF["Cifrado<br/>Sobre AES-256-GCM, indice ciego HMAC, proveedores de claves<br/>(Key Vault y local)"]
        MSG["Mensajeria<br/>Bandeja de salida, adaptadores falsos<br/>(Resend y Twilio planificados)"]
        ALM["Almacenamiento<br/>Adaptador de R2 y saneado de logotipos"]
        CAC["Cache<br/>HybridCache y Redis"]
        JOBS["TareasEnSegundoPlano<br/>Trabajos de Hangfire"]
    end

    SD["MesaPartes.ServiceDefaults<br/>OpenTelemetry, salud, redaccion de datos personales"]

    CTRL --> CU
    MW --> PUERTOS
    CFG --> CU
    CU --> PUERTOS
    CU --> REGLAS
    PUERTOS --> REGLAS

    PERS -. implementa .-> PUERTOS
    IDEN -. implementa .-> CU
    CIF -. implementa .-> PUERTOS
    MSG -. implementa .-> PUERTOS
    ALM -. implementa .-> PUERTOS
    CAC -. implementa .-> PUERTOS
    JOBS --> CU

    INF --> REGLAS
    API -. "composicion de dependencias (unica referencia a Infrastructure)" .-> INF
    API --> SD
```

**Explicación.** El diagrama muestra la arquitectura en capas del backend y el sentido de las dependencias, que NetArchTest verifica en las pruebas de arquitectura. Domain no depende de ningún proyecto ni de paquetes de infraestructura y concentra las reglas de negocio. Application depende únicamente de Domain; contiene los casos de uso y declara los puertos (interfaces) que necesita, como el protector de datos, el contexto de institución o los enviadores de correo y SMS. Infrastructure referencia a Application (y, a través de ella, a Domain) e implementa esos puertos con EF Core, Identity, Key Vault, R2, HybridCache con Redis y Hangfire; los trabajos de segundo plano solo llaman a casos de uso. Api contiene únicamente controladores, middleware y configuración, sin reglas de negocio ni acceso a datos; solo ella (junto con AppHost) referencia a Infrastructure, y lo hace para componer las dependencias al arrancar. En esta capa, la resolución de la institución es el primer middleware y fija el contexto que más tarde usan el filtro global de EF Core y las políticas RLS. Los adaptadores reales de correo (Resend) y SMS (Twilio) figuran como planificados porque hoy solo existen los adaptadores falsos y el buzón de desarrollo.

---

## 2.2 Componentes del módulo 2 (planificado)

Fuentes: sección «Estructura del proyecto» y «Reglas de capas» de [plan.md del módulo 2](../../specs/002-tramites-pagos-derivacion/plan.md), y [research.md](../../specs/002-tramites-pagos-derivacion/research.md) (R-201, R-205, R-209, R-210 y R-215). **Todo lo de esta sección está planificado**: el módulo 2 no tiene código todavía. No se crea ningún proyecto nuevo; las carpetas son hermanas de las del módulo 1 dentro de cada capa.

```mermaid
flowchart TB
    subgraph API2["MesaPartes.Api - controladores del módulo 2 (planificado)"]
        direction TB
        CTRL2["Controladores<br/>Tramites, Presentaciones, Expedientes, Pagos,<br/>WebhookMercadoPago, CasillaNotificaciones, Gestion,<br/>AdminTramites, AdminPagos"]
        DEV["DevMercadoPago<br/>solo Development y Testing"]
    end

    subgraph APP2["MesaPartes.Application - casos de uso y puertos nuevos"]
        direction TB
        CU2["Casos de uso<br/>Tramites, Presentacion, Pagos, Expedientes,<br/>Gestion, Notificaciones, Plazos"]
        PUERTOS2["Puertos nuevos<br/>IPasarelaDePagos, IAlmacenDeDocumentos,<br/>IGeneradorDeCodigos"]
        PUERTOM1["Puerto declarado en el módulo 1<br/>IConsultaDeTramitesActivos<br/>(implementación por defecto: lista vacía)"]
    end

    subgraph DOM2["MesaPartes.Domain - reglas nuevas, sin dependencias"]
        direction TB
        REGLAS2["Tramites, Expedientes (estados y transiciones, regla del propio expediente),<br/>Plazos (CalculadoraDePlazos), Pagos (firma del webhook, estados),<br/>Documentos (firma de bytes, límites), Firmas, Constancias, Notificaciones"]
    end

    subgraph INF2["MesaPartes.Infrastructure - adaptadores nuevos"]
        direction TB
        MP["Pagos<br/>ClienteMercadoPago (HttpClient tipado, sin SDK)"]
        SIM["Pagos<br/>PasarelaSimulada y firmador de webhooks<br/>solo Development y Testing"]
        DOCS["Almacenamiento<br/>AlmacenDeDocumentosR2 (bucket privado, cifrado AES-256-GCM)"]
        PERS2["Persistencia<br/>19 tablas con RLS, consulta de trámites activos"]
        JOBS2["TareasEnSegundoPlano<br/>BarridoDeExpedientes, RecalcularVencimientos,<br/>RevisarPagosPendientes, LimpiarBorradores"]
    end

    EXIST["Componentes del módulo 1 reutilizados<br/>IProtectorDeDatos, ICalendarioInstitucional, IBandejaDeSalida,<br/>IContextoDeInstitucion, auditoría, HybridCache, Hangfire"]

    CTRL2 --> CU2
    DEV --> PUERTOS2
    CU2 --> PUERTOS2
    CU2 --> REGLAS2
    CU2 --> EXIST
    PUERTOS2 --> REGLAS2

    MP -. implementa .-> PUERTOS2
    SIM -. implementa .-> PUERTOS2
    DOCS -. implementa .-> PUERTOS2
    PERS2 -. implementa .-> PUERTOM1
    JOBS2 --> CU2
    INF2 --> REGLAS2
```

**Explicación.** El módulo 2 respeta las mismas reglas de dependencia que el módulo 1, que NetArchTest verifica. Domain concentra las reglas nuevas y sigue sin depender de nada: la calculadora de plazos (que consulta el calendario mediante una interfaz), la tabla de transiciones de estado, la validación de la firma del webhook, las reglas de archivos y la firma electrónica simple. Application contiene los casos de uso y declara tres puertos nuevos: la pasarela de pagos, el almacén de documentos y el generador de códigos de verificación. Infrastructure los implementa: el cliente HTTP tipado de Mercado Pago (sin SDK), el almacén de documentos en R2 con cifrado en la aplicación y los trabajos de segundo plano; el adaptador simulado de pagos y el controlador de desarrollo solo se registran en `Development` y `Testing`, y la aplicación no arranca si se pide el modo simulado en otro entorno. Api solo expone controladores. Hay un caso especial de dependencia entre módulos: el horario del módulo 1 debe saber si existen trámites activos para rechazar un horario vacío. Como el módulo 1 no puede depender del módulo 2, declara el puerto `IConsultaDeTramitesActivos` (con una implementación vacía por defecto) y el módulo 2 lo implementa en su capa de persistencia; una regla de arquitectura impide cualquier otra referencia del módulo 1 al módulo 2.
