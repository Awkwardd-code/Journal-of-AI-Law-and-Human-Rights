using MongoDB.Driver;
using Journal.Core.Authentication;

namespace Journal.Infrastructure.MongoDB;

public sealed class MongoIndexConfiguration
{
    public async Task ConfigureAsync(MongoDbContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var articleKeys = Builders<Journal.Core.Article>.IndexKeys
            .Ascending(x => x.Slug);
        await context.GetCollection<Journal.Core.Article>("articles").Indexes.CreateOneAsync(
            new CreateIndexModel<Journal.Core.Article>(articleKeys,
                new CreateIndexOptions<Journal.Core.Article> { Unique = true, Sparse = true }),
            cancellationToken: cancellationToken);

        var issueKeys = Builders<Journal.Core.JournalIssue>.IndexKeys
            .Ascending(x => x.Slug);
        await context.GetCollection<Journal.Core.JournalIssue>("issues").Indexes.CreateOneAsync(
            new CreateIndexModel<Journal.Core.JournalIssue>(issueKeys,
                new CreateIndexOptions<Journal.Core.JournalIssue> { Unique = true, Sparse = true }),
            cancellationToken: cancellationToken);
    }

    public async Task ConfigureManuscriptIndexesAsync(
        MongoDbContext context,
        string collectionName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var submissions = context.GetCollection<Journal.Core.ManuscriptSubmission>(collectionName);
        await submissions.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<Journal.Core.ManuscriptSubmission>(
                Builders<Journal.Core.ManuscriptSubmission>.IndexKeys.Ascending(item => item.ReferenceNumber),
                new CreateIndexOptions { Unique = true, Name = "ux_submissions_reference_number" }),
            new CreateIndexModel<Journal.Core.ManuscriptSubmission>(
                Builders<Journal.Core.ManuscriptSubmission>.IndexKeys
                    .Ascending(item => item.OwnerUserId)
                    .Descending(item => item.SubmittedAtUtc),
                new CreateIndexOptions { Name = "ix_submissions_owner_date" }),
            new CreateIndexModel<Journal.Core.ManuscriptSubmission>(
                Builders<Journal.Core.ManuscriptSubmission>.IndexKeys
                    .Ascending(item => item.Status)
                    .Descending(item => item.SubmittedAtUtc),
                new CreateIndexOptions { Name = "ix_submissions_status_date" }),
            new CreateIndexModel<Journal.Core.ManuscriptSubmission>(
                Builders<Journal.Core.ManuscriptSubmission>.IndexKeys
                    .Ascending("ReviewerAssignments.ReviewerUserId")
                    .Ascending("ReviewerAssignments.Status")
                    .Ascending("ReviewerAssignments.DeadlineUtc"),
                new CreateIndexOptions { Name = "ix_submissions_reviewer_assignments" })
        ], cancellationToken);
    }

    public async Task ConfigureAuthenticationIndexesAsync(
        MongoDbContext context,
        MongoDbSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(settings);

        var users = context.GetCollection<AuthUser>(Collection(settings, "Users", "users"));
        var userEmailFilter = Builders<AuthUser>.Filter.And(
            Builders<AuthUser>.Filter.Type(x => x.NormalizedEmail, global::MongoDB.Bson.BsonType.String),
            Builders<AuthUser>.Filter.Gt(x => x.NormalizedEmail, ""));
        await users.Indexes.CreateOneAsync(
            new CreateIndexModel<AuthUser>(
                Builders<AuthUser>.IndexKeys.Ascending(x => x.NormalizedEmail),
                new CreateIndexOptions<AuthUser>
                {
                    Unique = true,
                    Name = "ux_users_normalized_email",
                    PartialFilterExpression = userEmailFilter
                }),
            cancellationToken: cancellationToken);
        var providerSubjectFilter = Builders<AuthUser>.Filter.And(
            Builders<AuthUser>.Filter.Type("Providers.Provider", global::MongoDB.Bson.BsonType.String),
            Builders<AuthUser>.Filter.Gt("Providers.Provider", ""),
            Builders<AuthUser>.Filter.Type("Providers.Subject", global::MongoDB.Bson.BsonType.String),
            Builders<AuthUser>.Filter.Gt("Providers.Subject", ""));
        await users.Indexes.CreateOneAsync(
            new CreateIndexModel<AuthUser>(
                Builders<AuthUser>.IndexKeys
                    .Ascending("Providers.Provider")
                    .Ascending("Providers.Subject"),
                new CreateIndexOptions<AuthUser>
                {
                    Unique = true,
                    Name = "ux_users_provider_provider_subject",
                    PartialFilterExpression = providerSubjectFilter
                }),
            cancellationToken: cancellationToken);

        var pending = context.GetCollection<PendingRegistration>(
            Collection(settings, "PendingRegistrations", "pending_registrations"));
        await pending.Indexes.CreateOneAsync(
            new CreateIndexModel<PendingRegistration>(
                Builders<PendingRegistration>.IndexKeys.Ascending(x => x.NormalizedEmail),
                new CreateIndexOptions { Unique = true, Name = "ux_pending_registrations_normalized_email" }),
            cancellationToken: cancellationToken);
        await pending.Indexes.CreateOneAsync(
            new CreateIndexModel<PendingRegistration>(
                Builders<PendingRegistration>.IndexKeys.Ascending(x => x.VerificationExpiresAtUtc),
                new CreateIndexOptions
                {
                    ExpireAfter = TimeSpan.FromHours(24),
                    Name = "ttl_pending_registrations_expiry"
                }),
            cancellationToken: cancellationToken);

        var resetTokens = context.GetCollection<PasswordResetToken>(
            Collection(settings, "PasswordResetTokens", "password_reset_tokens"));
        await resetTokens.Indexes.CreateOneAsync(
            new CreateIndexModel<PasswordResetToken>(
                Builders<PasswordResetToken>.IndexKeys.Ascending(x => x.TokenHash),
                new CreateIndexOptions { Unique = true, Name = "ux_password_reset_token_hash" }),
            cancellationToken: cancellationToken);
        await resetTokens.Indexes.CreateOneAsync(
            new CreateIndexModel<PasswordResetToken>(
                Builders<PasswordResetToken>.IndexKeys
                    .Ascending(x => x.ExpiresAtUtc)
                    .Ascending(x => x.UserId),
                new CreateIndexOptions { Name = "ix_password_reset_user_expiry" }),
            cancellationToken: cancellationToken);
        await resetTokens.Indexes.CreateOneAsync(
            new CreateIndexModel<PasswordResetToken>(
                Builders<PasswordResetToken>.IndexKeys.Ascending(x => x.ExpiresAtUtc),
                new CreateIndexOptions { ExpireAfter = TimeSpan.Zero, Name = "ttl_password_reset_tokens_expiry" }),
            cancellationToken: cancellationToken);

        var sessions = context.GetCollection<AuthSession>(
            Collection(settings, "AuthSessions", "auth_sessions"));
        await sessions.Indexes.CreateOneAsync(
            new CreateIndexModel<AuthSession>(
                Builders<AuthSession>.IndexKeys.Ascending(x => x.SessionIdHash),
                new CreateIndexOptions { Unique = true, Name = "ux_auth_sessions_hash" }),
            cancellationToken: cancellationToken);
        await sessions.Indexes.CreateOneAsync(
            new CreateIndexModel<AuthSession>(
                Builders<AuthSession>.IndexKeys.Ascending(x => x.UserId),
                new CreateIndexOptions { Name = "ix_auth_sessions_user" }),
            cancellationToken: cancellationToken);
        await sessions.Indexes.CreateOneAsync(
            new CreateIndexModel<AuthSession>(
                Builders<AuthSession>.IndexKeys.Ascending(x => x.ExpiresAtUtc),
                new CreateIndexOptions { ExpireAfter = TimeSpan.Zero, Name = "ttl_auth_sessions_expiry" }),
            cancellationToken: cancellationToken);
    }

    private static string Collection(MongoDbSettings settings, string key, string fallback) =>
        settings.Collections.TryGetValue(key, out var configured) && !string.IsNullOrWhiteSpace(configured)
            ? configured
            : fallback;
}
