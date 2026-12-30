using SharpNote.Host.Hosting;
using SharpNote.Host.Logging;
using SharpNote.Host.Mcp;

var builder = WebApplication.CreateBuilder(args);

builder.AddHostLogging();

builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(170));
builder.Services.AddSharpNote(builder.Configuration, builder.Environment);

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSharpNoteOpenApi();
}

var app = builder.Build();

app.UseSharpNotePipeline();
app.UseSharpNoteHealthChecks();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

app.MapControllers();
app.MapSharpNoteMcp();

app.Run();

public partial class Program;
