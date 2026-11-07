using SharpNote.Host.Logging;

var builder = WebApplication.CreateBuilder(args);

builder.AddHostLogging();

builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseHostRequestLogging();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthorization();

app.MapControllers();

app.Run();

public partial class Program;
