using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Infrastructure.Auth;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddSharpNoteInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<SharpNoteDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("SharpNote")));

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IAccessTokenGenerator, JwtAccessTokenGenerator>();

        return services;
    }
}
