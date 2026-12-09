using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common.Behaviors;

namespace SharpNote.Application;

public static class DependencyInjection
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteApplication()
        {
            var assembly = Assembly.GetExecutingAssembly();

            services.AddMediatR(configuration =>
            {
                configuration.RegisterServicesFromAssembly(assembly);
                configuration.AddOpenBehavior(typeof(ValidationBehavior<,>));
            });
            services.AddValidatorsFromAssembly(assembly);
            services.AddScoped<IAuthSessionIssuer, AuthSessionIssuer>();

            return services;
        }
    }
}
