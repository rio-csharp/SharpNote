using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Infrastructure.Auth;
using SharpNote.Infrastructure.Notebooks;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Infrastructure;

public static class DependencyInjection
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteInfrastructure(IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString("SharpNote");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("'ConnectionStrings:SharpNote' is required.");
            }

            services.AddDbContext<SharpNoteDbContext>(options => options.UseSqlServer(connectionString));

            services
                .AddOptions<JwtOptions>()
                .Bind(configuration.GetRequiredSection(JwtOptions.SectionName))
                .Validate(options => !string.IsNullOrWhiteSpace(options.Issuer), "'Jwt:Issuer' is required.")
                .Validate(options => !string.IsNullOrWhiteSpace(options.Audience), "'Jwt:Audience' is required.")
                .Validate(
                    options =>
                        !string.IsNullOrEmpty(options.SigningKey)
                        && Encoding.UTF8.GetByteCount(options.SigningKey) >= JwtOptions.MinimumSigningKeyLength,
                    $"'Jwt:SigningKey' must be at least {JwtOptions.MinimumSigningKeyLength} bytes long."
                )
                .Validate(options => options.AccessTokenLifetimeMinutes > 0, "'Jwt:AccessTokenLifetimeMinutes' must be positive.")
                .ValidateOnStart();

            services
                .AddOptions<AuthOptions>()
                .Bind(configuration.GetRequiredSection(AuthOptions.SectionName))
                .Validate(options => options.RefreshTokenLifetimeDays > 0, "'Auth:RefreshTokenLifetimeDays' must be positive.")
                .ValidateOnStart();

            services
                .AddOptions<AccessCodeEncryptionOptions>()
                .Bind(configuration.GetRequiredSection(AccessCodeEncryptionOptions.SectionName))
                .Validate(
                    options => AccessCodeEncryptionOptions.IsValidKeyId(options.KeyId),
                    $"'{AccessCodeEncryptionOptions.SectionName}:KeyId' is invalid."
                )
                .Validate(
                    options => AccessCodeEncryptionOptions.TryReadKey(options.Key, out _),
                    $"'{AccessCodeEncryptionOptions.SectionName}:Key' must be a base64-encoded {AccessCodeEncryptionOptions.KeyLength}-byte key."
                )
                .Validate(
                    options =>
                        options.PreviousKeys.All(entry =>
                            AccessCodeEncryptionOptions.IsValidKeyId(entry.Key)
                            && AccessCodeEncryptionOptions.TryReadKey(entry.Value, out _)
                        ),
                    $"'{AccessCodeEncryptionOptions.SectionName}:PreviousKeys' contains an invalid entry."
                )
                .ValidateOnStart();

            services.AddSingleton<AccessCodeProtector>();
            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<IDbExceptionTranslator, SqlServerDbExceptionTranslator>();
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<RefreshTokenService>();
            services.AddScoped<IRefreshTokenService>(provider => provider.GetRequiredService<RefreshTokenService>());
            services.AddHostedService<RefreshTokenCleanupService>();
            services.AddScoped<INotebookRepository, NotebookRepository>();
            services.AddScoped<INotebookShareRepository, NotebookShareRepository>();
            services.AddScoped<INotebookAccessRepository, NotebookAccessRepository>();
            services.AddScoped<IPageRepository, PageRepository>();
            services.AddSingleton<IAccessSecretService, AccessSecretService>();
            services.AddSingleton<IRegistrationPolicy, RegistrationPolicy>();
            services.AddSingleton<IPasswordHasher, PasswordHasher>();
            services.AddSingleton<IAccessTokenGenerator, JwtAccessTokenGenerator>();

            return services;
        }
    }
}
