using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MesaPartes.Application.Compartido;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Codigos;

/// <summary>
/// Generador de códigos numéricos con <see cref="RandomNumberGenerator"/> (T055, R-06). Usa <c>GetInt32</c>, que no tiene
/// sesgo de módulo, y conserva los ceros a la izquierda.
/// </summary>
public sealed class GeneradorDeCodigosCriptografico(int longitud = 6) : IGeneradorDeCodigos
{
    public string Generar()
    {
        var tope = (int)Math.Pow(10, longitud);
        return RandomNumberGenerator.GetInt32(0, tope).ToString("D" + longitud, CultureInfo.InvariantCulture);
    }
}

/// <summary>Implementación de <see cref="ICodigosDeVerificacion"/> (T055, FR-009, FR-013, R-06).</summary>
public sealed class CodigosDeVerificacion(
    ICodigosRepositorio repositorio,
    IHasherDeCodigos hasher,
    IGeneradorDeCodigos generador,
    IReloj reloj,
    SeguridadOptions opciones) : ICodigosDeVerificacion
{
    private static readonly string[] Canales = ["correo", "sms"];
    private static readonly string[] Propositos = ["registro", "activacion_invitacion"];

    public async Task<Resultado<CodigoEmitido>> EmitirAsync(SolicitudDeCodigo solicitud, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        ValidarCanalYProposito(solicitud.Canal, solicitud.Proposito);
        ArgumentException.ThrowIfNullOrWhiteSpace(solicitud.Destino);

        var ahora = reloj.AhoraUtc;
        var destino = NormalizarDestino(solicitud.Canal, solicitud.Destino);

        // Límites por destino, contados en la base de datos: un envío rechazado no se guarda ni invalida el código vigente.
        var ultimo = await repositorio.UltimoEnvioAsync(solicitud.Canal, destino, cancelacion);
        if (ultimo is { } anterior && ahora - anterior < opciones.EsperaEntreEnvios)
        {
            var faltan = (int)Math.Ceiling((opciones.EsperaEntreEnvios - (ahora - anterior)).TotalSeconds);
            return Resultado.Fallo<CodigoEmitido>(ErrorDeDominio.DemasiadasSolicitudes(
                "demasiadas_solicitudes", $"Espere {faltan} segundos antes de pedir otro código."));
        }

        var enLaVentana = await repositorio.ContarEnviosDesdeAsync(
            solicitud.Canal, destino, ahora - opciones.VentanaDeEnvios, cancelacion);
        if (enLaVentana >= opciones.MaximoDeEnviosPorHora)
        {
            return Resultado.Fallo<CodigoEmitido>(ErrorDeDominio.DemasiadasSolicitudes(
                "demasiadas_solicitudes", "Se superó el máximo de códigos por hora. Inténtelo más tarde."));
        }

        var codigo = generador.Generar();
        var nuevo = new NuevoCodigo(
            Guid.CreateVersion7(), string.Empty, ahora, ahora + opciones.VigenciaDelCodigo);
        nuevo = nuevo with { CodigoHash = hasher.Hash(nuevo.Id, codigo) };

        await repositorio.ReemplazarAsync(
            solicitud.Propietario, solicitud.Canal, solicitud.Proposito, destino, nuevo, ahora, cancelacion);
        return Resultado.Exito(new CodigoEmitido(nuevo.Id, codigo, nuevo.ExpiraEn));
    }

    public async Task<Resultado> VerificarAsync(
        PropietarioDeCodigo propietario, string canal, string proposito, string codigo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(propietario);
        ValidarCanalYProposito(canal, proposito);

        var guardado = await repositorio.ObtenerVigenteAsync(propietario, canal, proposito, cancelacion);
        if (guardado is null)
        {
            return Fallo("codigo_invalido", "El código no es correcto.");
        }

        if (reloj.AhoraUtc >= guardado.ExpiraEn)
        {
            return Fallo("codigo_vencido", "El código venció. Solicite uno nuevo.");
        }

        if (guardado.Intentos >= opciones.MaximoDeIntentosDelCodigo)
        {
            return Fallo("intentos_agotados", "Superó el número de intentos. Solicite un código nuevo.");
        }

        if (!Coincide(guardado, codigo))
        {
            var intentos = await repositorio.RegistrarIntentoFallidoAsync(guardado.Id, cancelacion);
            return intentos >= opciones.MaximoDeIntentosDelCodigo
                ? Fallo("intentos_agotados", "Superó el número de intentos. Solicite un código nuevo.")
                : Fallo("codigo_invalido", "El código no es correcto.");
        }

        // Un solo uso: si otro proceso lo consumió entre la lectura y ahora, este intento no vale.
        return await repositorio.MarcarUsadoAsync(guardado.Id, reloj.AhoraUtc, cancelacion)
            ? Resultado.Exito()
            : Fallo("codigo_invalido", "El código no es correcto.");
    }

    private bool Coincide(CodigoGuardado guardado, string codigo)
    {
        var formatoValido = codigo.Length == opciones.LongitudDelCodigo && codigo.All(char.IsAsciiDigit);
        // Se calcula el hash también con un formato inválido para no distinguir los casos por el tiempo de respuesta.
        var calculado = Encoding.UTF8.GetBytes(hasher.Hash(guardado.Id, codigo));
        var esperado = Encoding.UTF8.GetBytes(guardado.CodigoHash);
        return CryptographicOperations.FixedTimeEquals(calculado, esperado) && formatoValido;
    }

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(ErrorDeDominio.Validacion(codigo, mensaje));

    private static void ValidarCanalYProposito(string canal, string proposito)
    {
        if (!Canales.Contains(canal, StringComparer.Ordinal))
        {
            throw new ArgumentException($"El canal '{canal}' no es válido.", nameof(canal));
        }

        if (!Propositos.Contains(proposito, StringComparer.Ordinal))
        {
            throw new ArgumentException($"El propósito '{proposito}' no es válido.", nameof(proposito));
        }
    }

    /// <summary>Correo en minúsculas y sin espacios; celular solo con dígitos.</summary>
    private static string NormalizarDestino(string canal, string destino)
        => canal == "sms"
            ? new string(destino.Where(char.IsAsciiDigit).ToArray())
            : destino.Trim().ToLowerInvariant();
}
