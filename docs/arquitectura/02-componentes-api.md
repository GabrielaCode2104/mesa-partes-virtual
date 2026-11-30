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
