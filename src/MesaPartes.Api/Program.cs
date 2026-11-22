var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();

var app = builder.Build();
app.MapControllers();
app.Run();

// Permite que las pruebas de integración referencien el punto de entrada.
public partial class Program;
