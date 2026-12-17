using Journal.Infrastructure.MongoDB;
using Journal.Application.Authentication;
using Journal.Infrastructure.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Journal.Core.Authentication;
using Journal.Infrastructure.Storage;

namespace Journal.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<MongoDbSettings>(
            configuration.GetSection(MongoDbSettings.SectionName));
        services.Configure<PrivateFileStorageOptions>(
            configuration.GetSection(PrivateFileStorageOptions.SectionName));
        services.Configure<CloudinaryOptions>(
            configuration.GetSection(CloudinaryOptions.SectionName));
        services.Configure<SmtpEmailOptions>(
            configuration.GetSection(SmtpEmailOptions.SectionName));
        services.AddSingleton<MongoDbContext>();
        services.AddSingleton<MongoIndexConfiguration>();
        services.AddSingleton<Journal.Core.IPublicJournalRepository, MongoPublicJournalRepository>();
        services.AddSingleton<Journal.Core.IManuscriptRepository, MongoManuscriptRepository>();
        services.AddSingleton<Journal.Core.IPrivateFileStorage, LocalPrivateFileStorage>();
        services.AddSingleton<Journal.Core.ICloudinaryImageCleanupRepository, MongoCloudinaryImageCleanupRepository>();
        services.AddSingleton<IAuthenticationRepository, MongoAuthenticationRepository>();
        services.AddSingleton(
            configuration.GetSection("Authentication").Get<AuthenticationServiceOptions>()
            ?? new AuthenticationServiceOptions());
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddScoped<IJournalAuthenticationService, JournalAuthenticationService>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddScoped<IPasswordHasher<AuthUser>, PasswordHasher<AuthUser>>();
        services.AddScoped<IPasswordHasher<PendingRegistration>, PasswordHasher<PendingRegistration>>();

        return services;
    }
}
