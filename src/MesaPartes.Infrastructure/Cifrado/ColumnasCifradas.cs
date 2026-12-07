using System.Reflection;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Invitaciones;
using MesaPartes.Infrastructure.Identidad;
using MesaPartes.Infrastructure.Persistencia.Entidades;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Una columna <c>bytea</c> cifrada y la propiedad en memoria con el texto en claro que la origina (T043, R-05). La
/// propiedad en claro no se mapea: el interceptor la cifra en <see cref="Cifrada"/> al guardar y la vuelve a llenar al
/// leer.
/// </summary>
public sealed class ColumnaCifrada
{
    public ColumnaCifrada(Type entidad, string tabla, string columna, string propiedadEnClaro, string propiedadCifrada)
    {
        Entidad = entidad;
        Tabla = tabla;
        Columna = columna;
        EnClaro = entidad.GetProperty(propiedadEnClaro)
            ?? throw new InvalidOperationException($"{entidad.Name} no tiene la propiedad {propiedadEnClaro}.");
        Cifrada = entidad.GetProperty(propiedadCifrada)
            ?? throw new InvalidOperationException($"{entidad.Name} no tiene la propiedad {propiedadCifrada}.");
        Identificador = entidad.GetProperty("Id")
            ?? throw new InvalidOperationException($"{entidad.Name} no tiene identificador.");
    }

    public Type Entidad { get; }

    /// <summary>Tabla, parte de los datos asociados del cifrado.</summary>
    public string Tabla { get; }

    /// <summary>Columna, parte de los datos asociados del cifrado.</summary>
    public string Columna { get; }

    /// <summary>Propiedad <c>string</c> con el texto en claro (no mapeada).</summary>
    public PropertyInfo EnClaro { get; }

    /// <summary>Propiedad <c>byte[]</c> con el valor cifrado (mapeada a la columna).</summary>
    public PropertyInfo Cifrada { get; }

    private PropertyInfo Identificador { get; }

    public string? LeerEnClaro(object entidad) => (string?)EnClaro.GetValue(entidad);

    public void EscribirEnClaro(object entidad, string? valor) => EnClaro.SetValue(entidad, valor);

    public byte[]? LeerCifrado(object entidad) => (byte[]?)Cifrada.GetValue(entidad);

    /// <summary>Identificador de la fila (UUID v7 generado por la aplicación), parte de los datos asociados.</summary>
    public Guid FilaDe(object entidad) => (Guid)Identificador.GetValue(entidad)!;
}

/// <summary>
/// Catálogo de las columnas de datos personales cifrados de las entidades de este módulo (T043). La clave de la
/// autenticación de dos pasos (<c>usuarios.clave_autenticador</c>) y los códigos de recuperación los protege el almacén
/// de usuarios, no este catálogo.
/// </summary>
public static class ColumnasCifradas
{
    private static readonly Dictionary<Type, ColumnaCifrada[]> PorEntidad = new[]
    {
        new ColumnaCifrada(typeof(Usuario), "usuarios", "dni", nameof(Usuario.Dni), nameof(Usuario.DniCifrado)),
        new ColumnaCifrada(typeof(Usuario), "usuarios", "nombres", nameof(Usuario.Nombres), nameof(Usuario.NombresCifrado)),
        new ColumnaCifrada(typeof(Usuario), "usuarios", "correo", nameof(Usuario.Correo), nameof(Usuario.CorreoCifrado)),
        new ColumnaCifrada(typeof(Usuario), "usuarios", "celular", nameof(Usuario.Celular), nameof(Usuario.CelularCifrado)),
        new ColumnaCifrada(
            typeof(MesaPartes.Domain.Identidad.RegistroPendiente), "registros_pendientes", "datos",
            nameof(MesaPartes.Domain.Identidad.RegistroPendiente.DatosEnClaro), nameof(MesaPartes.Domain.Identidad.RegistroPendiente.Datos)),
        new ColumnaCifrada(typeof(Invitacion), "invitaciones", "nombres", nameof(Invitacion.NombresEnClaro), nameof(Invitacion.Nombres)),
        new ColumnaCifrada(typeof(Invitacion), "invitaciones", "correo", nameof(Invitacion.CorreoEnClaro), nameof(Invitacion.Correo)),
        new ColumnaCifrada(
            typeof(InvitacionPlataforma), "invitaciones_plataforma", "nombres",
            nameof(InvitacionPlataforma.NombresEnClaro), nameof(InvitacionPlataforma.Nombres)),
        new ColumnaCifrada(
            typeof(InvitacionPlataforma), "invitaciones_plataforma", "correo",
            nameof(InvitacionPlataforma.CorreoEnClaro), nameof(InvitacionPlataforma.Correo)),
        new ColumnaCifrada(
            typeof(MensajeSaliente), "mensajes_salientes", "destinatario",
            nameof(MensajeSaliente.DestinatarioEnClaro), nameof(MensajeSaliente.Destinatario)),
        new ColumnaCifrada(
            typeof(MensajeSaliente), "mensajes_salientes", "parametros",
            nameof(MensajeSaliente.ParametrosEnClaro), nameof(MensajeSaliente.Parametros)),

        // Presentación del trámite (T251): datos del estudiante, nombre original del adjunto y comentario del movimiento.
        new ColumnaCifrada(
            typeof(BorradorDePresentacion), "borradores_presentacion", "beneficiario_nombres",
            nameof(BorradorDePresentacion.BeneficiarioNombresEnClaro), nameof(BorradorDePresentacion.BeneficiarioNombres)),
        new ColumnaCifrada(
            typeof(BorradorDePresentacion), "borradores_presentacion", "beneficiario_dni",
            nameof(BorradorDePresentacion.BeneficiarioDniEnClaro), nameof(BorradorDePresentacion.BeneficiarioDni)),
        new ColumnaCifrada(
            typeof(BeneficiarioDeExpediente), "beneficiarios", "nombres",
            nameof(BeneficiarioDeExpediente.NombresEnClaro), nameof(BeneficiarioDeExpediente.Nombres)),
        new ColumnaCifrada(
            typeof(BeneficiarioDeExpediente), "beneficiarios", "dni",
            nameof(BeneficiarioDeExpediente.DniEnClaro), nameof(BeneficiarioDeExpediente.Dni)),
        new ColumnaCifrada(typeof(Adjunto), "adjuntos", "nombre_original", nameof(Adjunto.NombreOriginalEnClaro), nameof(Adjunto.NombreOriginal)),
        new ColumnaCifrada(typeof(Movimiento), "movimientos", "comentario", nameof(Movimiento.Comentario), nameof(Movimiento.ComentarioCifrado)),

        // Gestión del expediente (T289): el motivo de la observación puede nombrar a personas.
        new ColumnaCifrada(typeof(Observacion), "observaciones", "motivo", nameof(Observacion.Motivo), nameof(Observacion.MotivoCifrado)),

        // Firmas (T303, data-model.md firmas.motivo [C]): el motivo de la denegación puede nombrar a personas; nulo al aprobar.
        new ColumnaCifrada(
            typeof(MesaPartes.Domain.Firmas.Firma), "firmas", "motivo_cifrado",
            nameof(MesaPartes.Domain.Firmas.Firma.Motivo), nameof(MesaPartes.Domain.Firmas.Firma.MotivoCifrado)),

        // Credenciales de Mercado Pago (T272, R-203): el token y la firma secreta del webhook.
        new ColumnaCifrada(
            typeof(MesaPartes.Domain.Pagos.CredencialesDePago), "credenciales_pago", "access_token",
            nameof(MesaPartes.Domain.Pagos.CredencialesDePago.AccessTokenEnClaro), nameof(MesaPartes.Domain.Pagos.CredencialesDePago.AccessToken)),
        new ColumnaCifrada(
            typeof(MesaPartes.Domain.Pagos.CredencialesDePago), "credenciales_pago", "webhook_secret",
            nameof(MesaPartes.Domain.Pagos.CredencialesDePago.WebhookSecretEnClaro), nameof(MesaPartes.Domain.Pagos.CredencialesDePago.WebhookSecret)),
    }.GroupBy(c => c.Entidad).ToDictionary(g => g.Key, g => g.ToArray());

    /// <summary>Todas las columnas cifradas del catálogo.</summary>
    public static IEnumerable<ColumnaCifrada> Todas => PorEntidad.Values.SelectMany(c => c);

    /// <summary>Las columnas cifradas del tipo de entidad indicado (vacío si no tiene).</summary>
    public static IReadOnlyList<ColumnaCifrada> De(Type entidad)
    {
        ArgumentNullException.ThrowIfNull(entidad);
        return PorEntidad.TryGetValue(entidad, out var columnas) ? columnas : [];
    }
}
