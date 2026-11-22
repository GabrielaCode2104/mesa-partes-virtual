namespace MesaPartes.Domain.Compartido;

/// <summary>
/// Resultado de una operación que puede fallar por una regla de negocio. Los fallos esperados se devuelven como
/// <see cref="ErrorDeDominio"/>; las excepciones quedan para situaciones inesperadas.
/// </summary>
public class Resultado
{
    protected Resultado(ErrorDeDominio? error)
    {
        Error = error;
    }

    public bool EsExito => Error is null;

    public bool EsFallo => !EsExito;

    /// <summary>Error del fallo; nulo si la operación tuvo éxito.</summary>
    public ErrorDeDominio? Error { get; }

    public static Resultado Exito() => new(null);

    public static Resultado Fallo(ErrorDeDominio error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Resultado(error);
    }

    public static Resultado<T> Exito<T>(T valor) => new(valor, null);

    public static Resultado<T> Fallo<T>(ErrorDeDominio error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Resultado<T>(default, error);
    }
}

/// <summary>Resultado que devuelve un valor cuando la operación tiene éxito; se crea con <see cref="Resultado"/>.</summary>
public sealed class Resultado<T> : Resultado
{
    private readonly T? _valor;

    internal Resultado(T? valor, ErrorDeDominio? error)
        : base(error)
    {
        _valor = valor;
    }

    /// <summary>Valor del éxito; leerlo en un fallo lanza <see cref="InvalidOperationException"/>.</summary>
    public T Valor => EsExito
        ? _valor!
        : throw new InvalidOperationException("Un resultado fallido no tiene valor.");
}
