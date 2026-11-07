using SharpNote.Host.Hosting;
using SharpNote.Host.Logging;

var builder = WebApplication.CreateBuilder(args);

builder.AddHostLogging();

builder.Services.AddSharpNote(builder.Configuration, builder.Environment);

var app = builder.Build();

app.UseSharpNotePipeline();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapControllers();

app.Run();

public partial class Program;
