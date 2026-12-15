using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace SharpNote.Application.Common.Messaging;

internal static class MessagingServiceCollectionExtensions
{
    public static IServiceCollection AddMessaging(this IServiceCollection services, Assembly assembly, params Type[] openBehaviorTypes)
    {
        services.AddScoped<ISender, Sender>();

        foreach (var type in assembly.DefinedTypes)
        {
            if (type.IsAbstract || type.IsInterface || type.IsGenericTypeDefinition)
            {
                continue;
            }

            foreach (var iface in type.ImplementedInterfaces)
            {
                if (iface.IsGenericType && iface.GetGenericTypeDefinition() == typeof(IRequestHandler<,>))
                {
                    services.AddTransient(iface, type.AsType());
                }
            }
        }

        foreach (var behaviorType in openBehaviorTypes)
        {
            services.AddTransient(typeof(IPipelineBehavior<,>), behaviorType);
        }

        return services;
    }
}
