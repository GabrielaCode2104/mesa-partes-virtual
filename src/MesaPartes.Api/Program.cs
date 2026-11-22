var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddControllers();

var app = builder.Build();
app.MapDefaultEndpoints();
app.MapControllers();
app.Run();

// Permite que las pruebas de integración referencien el punto de entrada.
public partial class Program;
