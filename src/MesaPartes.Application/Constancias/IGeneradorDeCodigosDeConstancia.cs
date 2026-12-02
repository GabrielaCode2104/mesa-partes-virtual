namespace MesaPartes.Application.Constancias;

/// <summary>
/// Genera los códigos de verificación de las constancias (FR-244, R-206): 12 caracteres del alfabeto de Crockford, aleatorios y
/// no secuenciales. Es un puerto para que las pruebas fijen el código. Se llama así, y no <c>IGeneradorDeCodigos</c> como dice
/// T249, porque ese nombre ya es el del generador de códigos de 6 dígitos del módulo 1.
/// </summary>
public interface IGeneradorDeCodigosDeConstancia
{
    string Generar();
}

/// <summary>Implementación de producción con el generador aleatorio del dominio.</summary>
public sealed class GeneradorDeCodigosDeConstanciaAleatorios : IGeneradorDeCodigosDeConstancia
{
    public string Generar() => MesaPartes.Domain.Constancias.CodigoDeVerificacion.Generar();
}
