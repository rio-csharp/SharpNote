using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application.Ai;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common.Behaviors;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Shared;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Pages.Shared;
using SharpNote.Application.Pronunciations;
using SharpNote.Application.Sessions;
using SharpNote.Application.Tools;

namespace SharpNote.Application;

public static class DependencyInjection
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddSharpNoteApplication()
        {
            var assembly = Assembly.GetExecutingAssembly();

            services.AddMessaging(assembly, typeof(ValidationBehavior<,>));
            services.AddValidatorsFromAssembly(assembly);

            services.AddScoped<ICurrentUserService, CurrentUserService>();
            services.AddScoped<IAuthSessionIssuer, AuthSessionIssuer>();
            services.AddScoped<ISessionService, SessionService>();

            services.AddScoped<INotebookAccessResolver, NotebookAccessResolver>();
            services.AddScoped<INotebookAccessCodeVerifier, NotebookAccessCodeVerifier>();
            services.AddScoped<INotebookReadAccessEvaluator, NotebookReadAccessEvaluator>();

            services.AddScoped<IPageAccessResolver, PageAccessResolver>();
            services.AddScoped<IPageSlugAllocator, PageSlugAllocator>();
            services.AddScoped<IMediaAccessEvaluator, MediaAccessEvaluator>();
            services.AddScoped<IUserStorageSecretService, UserStorageSecretService>();
            services.AddScoped<WordPronunciationResolver>();

            services.AddScoped<SharpNoteToolRegistry>();
            services.AddScoped<IAiToolProvider>(provider => provider.GetRequiredService<SharpNoteToolRegistry>());
            services.AddScoped<AiToolInvoker>();
            services.AddScoped<AiSessionCompactor>();
            services.AddScoped<AiChatService>();

            return services;
        }
    }
}
