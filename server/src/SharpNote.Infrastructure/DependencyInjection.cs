using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Infrastructure.Auth;
using SharpNote.Infrastructure.Notebooks;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddSharpNoteInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SharpNote");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("'ConnectionStrings:SharpNote' is required.");
        }

        services.AddDbContext<SharpNoteDbContext>(options => options.UseSqlServer(connectionString));

        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetRequiredSection(AuthOptions.SectionName))
            .Validate(options => options.RefreshTokenLifetimeDays > 0, "'Auth:RefreshTokenLifetimeDays' must be positive.")
            .ValidateOnStart();

        services.AddOptions<AccessCodeEncryptionOptions>()
            .Bind(configuration.GetRequiredSection(AccessCodeEncryptionOptions.SectionName))
            .Validate(options => AccessCodeEncryptionOptions.TryReadKey(options.Key, out _), $"'{AccessCodeEncryptionOptions.SectionName}:Key' must be a base64-encoded {AccessCodeEncryptionOptions.KeyLength}-byte key.")
            .ValidateOnStart();

        services.AddSingleton<AccessCodeProtector>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();
        services.AddScoped<INotebookRepository, NotebookRepository>();
        services.AddScoped<INotebookShareRepository, NotebookShareRepository>();
        services.AddScoped<INotebookAccessRepository, NotebookAccessRepository>();
        services.AddSingleton<IAccessSecretService, AccessSecretService>();
        services.AddSingleton<IRegistrationPolicy, RegistrationPolicy>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IAccessTokenGenerator, JwtAccessTokenGenerator>();

        return services;
    }
}
