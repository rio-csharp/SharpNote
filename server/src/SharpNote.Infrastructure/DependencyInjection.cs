using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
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

            services.AddOptions<JwtOptions>().Bind(configuration.GetRequiredSection(JwtOptions.SectionName)).ValidateOnStart();
            services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();

            services.AddOptions<AuthOptions>().Bind(configuration.GetRequiredSection(AuthOptions.SectionName)).ValidateOnStart();
            services.AddSingleton<IValidateOptions<AuthOptions>, AuthOptionsValidator>();

            services
                .AddOptions<AccessCodeEncryptionOptions>()
                .Bind(configuration.GetRequiredSection(AccessCodeEncryptionOptions.SectionName))
                .ValidateOnStart();
            services.AddSingleton<IValidateOptions<AccessCodeEncryptionOptions>, AccessCodeEncryptionOptionsValidator>();

            services.AddSingleton<AccessCodeProtector>();
            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<IDbExceptionTranslator, SqlServerDbExceptionTranslator>();
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            services.AddScoped<IUserRepository, UserRepository>();
            services.AddSingleton<IRefreshTokenHasher, RefreshTokenHasher>();
            services.AddScoped<RefreshTokenStore>();
            services.AddScoped<IRefreshTokenStore>(provider => provider.GetRequiredService<RefreshTokenStore>());
            services.AddScoped<IExpiredRefreshTokenCleaner>(provider => provider.GetRequiredService<RefreshTokenStore>());
            services.AddScoped<IRefreshTokenService, RefreshTokenService>();
            services.AddHostedService<RefreshTokenCleanupService>();
            services.AddScoped<INotebookRepository, NotebookRepository>();
            services.AddScoped<INotebookShareRepository, NotebookShareRepository>();
            services.AddScoped<INotebookAccessRepository, NotebookAccessRepository>();
            services.AddScoped<IPageRepository, PageRepository>();
            services.AddSingleton<IAccessSecretService, AccessSecretService>();
            services.AddSingleton<IRegistrationPolicy, RegistrationPolicy>();
            services.AddSingleton<IPasswordHasher, PasswordHasher>();
            services.AddSingleton<IJwtSigningKeyProvider, SymmetricJwtSigningKeyProvider>();
            services.AddSingleton<IJwtValidationParametersProvider, JwtValidationParametersProvider>();
            services.AddSingleton<IAccessTokenGenerator, JwtAccessTokenGenerator>();

            return services;
        }
    }
}
