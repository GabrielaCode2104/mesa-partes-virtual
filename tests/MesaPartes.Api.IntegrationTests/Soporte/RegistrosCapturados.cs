using System.Text;
using Microsoft.Extensions.Logging;

namespace MesaPartes.Api.IntegrationTests.Soporte;

/// <summary>
/// Proveedor de registros que conserva todo lo que la API registra (T265): categoría, mensaje, valores estructurados, estado de
/// los ámbitos y excepción. Se conecta a <see cref="Invitaciones.EscenarioDeInvitaciones"/> con el nivel <c>Trace</c>.
/// </summary>
internal sealed class RegistrosCapturados : ILoggerProvider
{
    private readonly List<string> _entradas = [];
    private readonly Lock _candado = new();

    public int Cantidad
    {
        get
        {
            lock (_candado)
            {
                return _entradas.Count;
            }
        }
    }

    public string Texto()
    {
        lock (_candado)
        {
            return string.Join('\n', _entradas);
        }
    }

    /// <summary>Descarta lo capturado hasta ahora (por ejemplo, la preparación de la prueba).</summary>
    public void Limpiar()
    {
        lock (_candado)
        {
            _entradas.Clear();
        }
    }

    public ILogger CreateLogger(string categoryName) => new Capturador(this, categoryName);

    public void Dispose()
    {
    }

    private void Agregar(string entrada)
    {
        lock (_candado)
        {
            _entradas.Add(entrada);
        }
    }

    private static void AgregarValores(StringBuilder texto, object? estado)
    {
        if (estado is IEnumerable<KeyValuePair<string, object?>> valores)
        {
            foreach (var (clave, valor) in valores)
            {
                texto.Append(' ').Append(clave).Append('=').Append(valor);
            }
        }
        else if (estado is not null)
        {
            texto.Append(' ').Append(estado);
        }
    }

    private sealed class Capturador(RegistrosCapturados dueno, string categoria) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            // El estado de un ámbito también llega a los registros estructurados: se conserva para revisarlo.
            var texto = new StringBuilder().Append(categoria).Append(" [ámbito]");
            AgregarValores(texto, state);
            dueno.Agregar(texto.ToString());
            return null;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            // T358: el nivel va entre corchetes para comprobar qué niveles llegan de cada categoría.
            var texto = new StringBuilder().Append(categoria).Append(" [").Append(logLevel).Append("]: ").Append(formatter(state, exception));
            AgregarValores(texto, state);
            if (exception is not null)
            {
                texto.Append(' ').Append(exception);
            }

            dueno.Agregar(texto.ToString());
        }
    }
}
