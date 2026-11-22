using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common.Abstractions;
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

        var authOptions = configuration.GetRequiredSection(AuthOptions.SectionName).Get<AuthOptions>()
            ?? throw new InvalidOperationException($"The configuration section '{AuthOptions.SectionName}' is missing.");
        authOptions.Validate();

        services.AddSingleton(authOptions);
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IAccessTokenGenerator, JwtAccessTokenGenerator>();

        return services;
    }
}
