using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Puertos;

/// <summary>
/// A quién pertenece un código: exactamente una de las tres referencias (cuenta existente, registro pendiente o
/// invitación), según el propósito (<c>data-model.md</c> «codigos_verificacion»).
/// </summary>
public sealed record PropietarioDeCodigo
{
    public PropietarioDeCodigo(Guid? usuarioId, Guid? registroPendienteId, Guid? invitacionId)
    {
        var referencias = new[] { usuarioId, registroPendienteId, invitacionId }.Count(r => r is not null);
        if (referencias != 1)
        {
            throw new ArgumentException("Un código pertenece a exactamente una cuenta, un registro pendiente o una invitación.");
        }

        UsuarioId = usuarioId;
        RegistroPendienteId = registroPendienteId;
        InvitacionId = invitacionId;
    }

    public Guid? UsuarioId { get; }

    public Guid? RegistroPendienteId { get; }

    public Guid? InvitacionId { get; }
}

/// <summary>
/// Pedido de un código. <paramref name="Destino"/> (correo o celular) sirve solo para contar los envíos por destino: nunca se
/// guarda en claro, solo su índice ciego.
/// </summary>
public sealed record SolicitudDeCodigo(PropietarioDeCodigo Propietario, string Canal, string Proposito, string Destino);

/// <summary>Código recién emitido. <see cref="Codigo"/> es la única vez que existe en claro: se entrega a la bandeja de salida.</summary>
public sealed record CodigoEmitido(Guid CodigoId, string Codigo, DateTimeOffset ExpiraEn);

/// <summary>
/// Códigos de verificación de un solo uso (FR-009, FR-013, R-06): 6 dígitos con generador criptográfico, guardados solo
/// como hash, vigencia, intentos máximos, un solo uso, el nuevo invalida el anterior, espera entre envíos y máximo por hora
/// por destino. Los parámetros salen de <c>SeguridadOptions</c>.
/// </summary>
public interface ICodigosDeVerificacion
{
    /// <summary>
    /// Emite un código nuevo e invalida el anterior del mismo propietario, canal y propósito. Falla con
    /// <c>demasiadas_solicitudes</c> si no pasó la espera mínima o se superó el máximo por hora para el destino; un envío
    /// rechazado no cuenta ni invalida el código vigente.
    /// </summary>
    Task<Resultado<CodigoEmitido>> EmitirAsync(SolicitudDeCodigo solicitud, CancellationToken cancelacion);

    /// <summary>
    /// Verifica un código. Errores: <c>codigo_invalido</c> (incorrecto, ya usado o inexistente), <c>codigo_vencido</c> e
    /// <c>intentos_agotados</c>. Un código correcto se consume.
    /// </summary>
    Task<Resultado> VerificarAsync(
        PropietarioDeCodigo propietario, string canal, string proposito, string codigo, CancellationToken cancelacion);
}

/// <summary>Código guardado: nunca incluye el código en claro.</summary>
public sealed record CodigoGuardado(Guid Id, string CodigoHash, int Intentos, DateTimeOffset ExpiraEn);

/// <summary>Código nuevo que se guarda; el identificador ya forma parte del hash.</summary>
public sealed record NuevoCodigo(Guid Id, string CodigoHash, DateTimeOffset CreadoEn, DateTimeOffset ExpiraEn);

/// <summary>
/// Almacén de códigos (Infrastructure, PostgreSQL). Los conteos por destino viven en la base de datos, no en memoria:
/// valen para todas las réplicas (R-11). Cada operación se guarda por sí sola.
/// </summary>
public interface ICodigosRepositorio
{
    /// <summary>Instante del último código enviado al destino por el canal; nulo si no hubo ninguno.</summary>
    Task<DateTimeOffset?> UltimoEnvioAsync(string canal, string destino, CancellationToken cancelacion);

    /// <summary>Códigos enviados al destino por el canal desde el instante indicado.</summary>
    Task<int> ContarEnviosDesdeAsync(string canal, string destino, DateTimeOffset desde, CancellationToken cancelacion);

    /// <summary>Invalida los códigos sin usar del propietario, canal y propósito y guarda el nuevo, en una sola operación.</summary>
    Task ReemplazarAsync(
        PropietarioDeCodigo propietario, string canal, string proposito, string destino, NuevoCodigo nuevo, DateTimeOffset ahora,
        CancellationToken cancelacion);

    /// <summary>El código más reciente sin usar del propietario, canal y propósito.</summary>
    Task<CodigoGuardado?> ObtenerVigenteAsync(
        PropietarioDeCodigo propietario, string canal, string proposito, CancellationToken cancelacion);

    /// <summary>
    /// Indica si el código sin usar más reciente del propietario, canal y propósito se envió a ese destino (por ejemplo, para
    /// comprobar que el celular con el que se activa una invitación es al que se enviaron los códigos).
    /// </summary>
    Task<bool> CoincideElDestinoAsync(
        PropietarioDeCodigo propietario, string canal, string proposito, string destino, CancellationToken cancelacion);

    /// <summary>Suma un intento fallido y devuelve el total.</summary>
    Task<int> RegistrarIntentoFallidoAsync(Guid id, CancellationToken cancelacion);

    /// <summary>Marca el código como usado solo si seguía sin usar; devuelve falso si otro proceso se adelantó.</summary>
    Task<bool> MarcarUsadoAsync(Guid id, DateTimeOffset ahora, CancellationToken cancelacion);
}

/// <summary>Hash del código ligado a su identificador y a la institución (HMAC con la clave de índice).</summary>
public interface IHasherDeCodigos
{
    string Hash(Guid codigoId, string codigo);
}

/// <summary>Genera el código en claro con una fuente de aleatoriedad criptográfica.</summary>
public interface IGeneradorDeCodigos
{
    string Generar();
}
