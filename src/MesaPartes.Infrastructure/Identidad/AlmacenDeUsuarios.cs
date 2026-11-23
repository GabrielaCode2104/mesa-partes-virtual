using MesaPartes.Application.Autenticacion;
using MesaPartes.Infrastructure.Cifrado;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Almacén de Identity con dos particularidades de seguridad (R-04):
/// la clave del autenticador TOTP se guarda cifrada en <c>clave_autenticador</c> con datos asociados completos, y
/// los códigos de recuperación se guardan como índice HMAC (nunca cifrados ni legibles), porque solo se comparan.
/// </summary>
/// <remarks>
/// Es genérico en el contexto: <c>MesaPartesDbContext</c> en la aplicación (T035) y el contexto provisional de la
/// prueba de concepto hasta que T043 la migre. El contexto debe mapear <see cref="Usuario"/> y la tabla de tokens.
/// </remarks>
public sealed class AlmacenDeUsuarios<TContexto>(
    TContexto contexto,
    ProtectorDeDatos protector,
    CalculadorDeIndiceCiego indices,
    IdentityErrorDescriber? describer = null)
    : UserStore<Usuario, IdentityRole<Guid>, TContexto, Guid>(contexto, describer)
    where TContexto : DbContext
{
    private const string Tabla = "usuarios";
    private const string ColumnaClave = "clave_autenticador";

    // Nombres internos que Identity usa para guardar los códigos de recuperación (privados en su clase base).
    private const string ProveedorInterno = "[AspNetUserStore]";
    private const string NombreCodigosDeRecuperacion = "RecoveryCodes";

    public override Task SetAuthenticatorKeyAsync(Usuario user, string key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        user.ClaveAutenticadorCifrada = protector.Cifrar(key, Tabla, ColumnaClave, user.Id);
        return Task.CompletedTask;
    }

    public override Task<string?> GetAuthenticatorKeyAsync(Usuario user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Task.FromResult(user.ClaveAutenticadorCifrada is null
            ? null
            : protector.Descifrar(user.ClaveAutenticadorCifrada, Tabla, ColumnaClave, user.Id));
    }

    public override Task ReplaceCodesAsync(Usuario user, IEnumerable<string> recoveryCodes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(recoveryCodes);
        return base.ReplaceCodesAsync(user, recoveryCodes.Select(c => IndiceDelCodigo(user, c)).ToList(), cancellationToken);
    }

    public override async Task<bool> RedeemCodeAsync(Usuario user, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        // No se usa la implementación base: vuelve a llamar a ReplaceCodesAsync (sobrescrito) y volvería a
        // aplicar el índice a los códigos restantes, que ya son índices.
        var indice = IndiceDelCodigo(user, code);
        var almacenados = await GetTokenAsync(user, ProveedorInterno, NombreCodigosDeRecuperacion, cancellationToken) ?? string.Empty;
        var restantes = almacenados.Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (!restantes.Contains(indice, StringComparer.Ordinal))
        {
            return false;
        }

        await base.ReplaceCodesAsync(user, restantes.Where(c => c != indice).ToList(), cancellationToken);
        return true;
    }

    private string IndiceDelCodigo(Usuario user, string codigo)
        => indices.Calcular($"recuperacion|{user.Id:N}", CodigosDeRecuperacion.Normalizar(codigo));
}
