using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace SharpNote.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddSharpNoteApplication(this IServiceCollection services)
    {
        services.AddMediatR(configuration =>
            configuration.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly()));

        return services;
    }
}
