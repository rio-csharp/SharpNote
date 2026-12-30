using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SharpNote.Application.Ai;
using SharpNote.Application.Ai.Abstractions;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Blocks.Abstractions;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Media;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.PersonalAccessTokens.Abstractions;
using SharpNote.Application.Pronunciations;
using SharpNote.Application.Pronunciations.Abstractions;
using SharpNote.Application.Search.Abstractions;
using SharpNote.Application.Sessions.Abstractions;
using SharpNote.Infrastructure.Ai;
using SharpNote.Infrastructure.Auth;
using SharpNote.Infrastructure.Media;
using SharpNote.Infrastructure.Notebooks;
using SharpNote.Infrastructure.OAuth;
using SharpNote.Infrastructure.Persistence;
using SharpNote.Infrastructure.Pronunciations;

namespace SharpNote.Infrastructure;

public static class DependencyInjection
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteInfrastructure(IConfiguration configuration)
        {
            services.TryAddSingleton(TimeProvider.System);
            services.AddPersistence(configuration);
            services.AddAuthInfrastructure(configuration);
            services.AddOAuthInfrastructure(configuration);
            services.AddNotebookInfrastructure(configuration);
            services.AddMediaInfrastructure(configuration);
            services.AddPronunciationInfrastructure(configuration);
            services.AddAiInfrastructure(configuration);

            return services;
        }

        private void AddValidatedOptions<TOptions, TValidator>(IConfiguration configuration, string sectionName)
            where TOptions : class
            where TValidator : class, IValidateOptions<TOptions>
        {
            services.AddOptions<TOptions>().Bind(configuration.GetRequiredSection(sectionName)).ValidateOnStart();
            services.AddSingleton<IValidateOptions<TOptions>, TValidator>();
        }

        private void AddPersistence(IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString("SharpNote");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("'ConnectionStrings:SharpNote' is required.");
            }

            services.AddDbContext<SharpNoteDbContext>(options => options.UseNpgsql(connectionString));
            services.AddSingleton<IDbExceptionTranslator, PostgreSqlDbExceptionTranslator>();
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            services.AddScoped<IDatabaseReadinessProbe, DatabaseReadinessProbe>();
            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<IPersonalAccessTokenRepository, PersonalAccessTokenRepository>();
            services.AddScoped<IOAuthClientStore, OAuthClientStore>();
            services.AddScoped<IOAuthAuthorizationCodeStore, OAuthAuthorizationCodeStore>();
            services.AddScoped<IOAuthGrantStore, OAuthGrantStore>();
            services.AddScoped<INotebookRepository, NotebookRepository>();
            services.AddScoped<INotebookReadStore, NotebookReadStore>();
            services.AddScoped<INotebookShareRepository, NotebookShareRepository>();
            services.AddScoped<INotebookShareReadStore, NotebookShareReadStore>();
            services.AddScoped<INotebookAccessRepository, NotebookAccessRepository>();
            services.AddScoped<IPageRepository, PageRepository>();
            services.AddScoped<IPageReadStore, PageReadStore>();
            services.AddScoped<IBlockRepository, BlockRepository>();
            services.AddScoped<ISearchReadStore, SearchReadStore>();
            services.AddScoped<IAiSessionRepository, AiSessionRepository>();
            services.AddScoped<IMediaAssetRepository, MediaAssetRepository>();
            services.AddScoped<IWordPronunciationRepository, WordPronunciationRepository>();
        }

        private void AddAuthInfrastructure(IConfiguration configuration)
        {
            services.AddValidatedOptions<JwtOptions, JwtOptionsValidator>(configuration, JwtOptions.SectionName);
            services.AddValidatedOptions<AuthOptions, AuthOptionsValidator>(configuration, AuthOptions.SectionName);

            services.AddSingleton<IJwtSigningKeyProvider, SymmetricJwtSigningKeyProvider>();
            services.AddSingleton<IJwtValidationParametersProvider, JwtValidationParametersProvider>();
            services.AddSingleton<IAccessTokenGenerator, JwtAccessTokenGenerator>();
            services.AddSingleton<IRegistrationPolicy, RegistrationPolicy>();
            services.AddSingleton<IPasswordHasher, PasswordHasher>();

            services.AddSingleton<IRefreshTokenPolicy, RefreshTokenPolicy>();
            services.AddSingleton<IRefreshTokenHasher, RefreshTokenHasher>();
            services.AddScoped<SessionStore>();
            services.AddScoped<ISessionStore>(provider => provider.GetRequiredService<SessionStore>());
            services.AddScoped<IExpiredRefreshTokenCleaner>(provider => provider.GetRequiredService<SessionStore>());
            services.AddHostedService<RefreshTokenCleanupService>();

            services.AddSingleton<IPersonalAccessTokenHasher, PersonalAccessTokenHasher>();
            services.AddScoped<IPersonalAccessTokenAuthenticator, PersonalAccessTokenAuthenticator>();
        }

        private void AddOAuthInfrastructure(IConfiguration configuration)
        {
            services.AddValidatedOptions<OAuthOptions, OAuthOptionsValidator>(configuration, OAuthOptions.SectionName);
            services.AddSingleton<IOAuthSettings, OAuthSettings>();
            services.AddSingleton<IOAuthJwtValidationParametersProvider, OAuthJwtValidationParametersProvider>();
            services.AddSingleton<IOAuthTokenGenerator, OAuthTokenGenerator>();
            services.AddSingleton<ICimdDocumentFetcher, HttpCimdDocumentFetcher>();
            services.AddScoped<IOAuthClientMetadataResolver, OAuthClientMetadataResolver>();
        }

        private void AddNotebookInfrastructure(IConfiguration configuration)
        {
            services.AddValidatedOptions<AccessCodeEncryptionOptions, AccessCodeEncryptionOptionsValidator>(
                configuration,
                AccessCodeEncryptionOptions.SectionName
            );

            services.AddSingleton<IAccessCodeGenerator, AccessCodeGenerator>();
            services.AddSingleton<IAccessCodeProtector, AccessCodeProtector>();
        }

        private void AddMediaInfrastructure(IConfiguration configuration)
        {
            services.AddValidatedOptions<MediaOptions, MediaOptionsValidator>(configuration, MediaOptions.SectionName);
            services.AddSingleton(provider => provider.GetRequiredService<IOptions<MediaOptions>>().Value);
            services.AddValidatedOptions<MediaUploadTicketOptions, MediaUploadTicketOptionsValidator>(
                configuration,
                MediaUploadTicketOptions.SectionName
            );
            services.AddSingleton<IMediaStorage, S3MediaStorage>();
            services.AddSingleton<IMediaUploadTicketService, HmacMediaUploadTicketService>();
            services.AddHostedService<PendingMediaDeletionWorker>();
        }

        private void AddPronunciationInfrastructure(IConfiguration configuration)
        {
            services.AddValidatedOptions<PronunciationOptions, PronunciationOptionsValidator>(
                configuration,
                PronunciationOptions.SectionName
            );
            services.AddSingleton(provider => provider.GetRequiredService<IOptions<PronunciationOptions>>().Value);
            services.AddSingleton<IPronunciationProvider, MerriamWebsterPronunciationProvider>();
        }

        private void AddAiInfrastructure(IConfiguration configuration)
        {
            services.AddValidatedOptions<AiOptions, AiOptionsValidator>(configuration, AiOptions.SectionName);
            services.AddSingleton<IPostConfigureOptions<AiOptions>, AiOptionsPostConfigure>();
            services.AddSingleton(provider => provider.GetRequiredService<IOptions<AiOptions>>().Value);
            services.AddSingleton<IAiChatClientFactory, OpenAiChatClientFactory>();
        }
    }
}
