using System.Security.Claims;
using System.Net.Mail;
using System.Threading.RateLimiting;
using Journal.Application.Authentication;
using Journal.Core.Authentication;
using Journal.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Serilog;

const string MainCookieScheme = "JournalCookie";
const string ExternalCookieScheme = "JournalExternal";
const string GoogleScheme = "Google";
const string SessionClaim = "session_id";
const string SecurityVersionClaim = "security_version";
const string ProfileImageClaim = "profile_image_url";

var localEnvironmentFile = LoadLocalEnvironment();

var loggerConfiguration = new LoggerConfiguration().WriteTo.Console();
var activeEnvironment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
                        ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
if (string.Equals(activeEnvironment, Environments.Development, StringComparison.OrdinalIgnoreCase))
{
    loggerConfiguration.WriteTo.File("logs/journal-web-.log", rollingInterval: RollingInterval.Day);
}
Log.Logger = loggerConfiguration.CreateLogger();

if (localEnvironmentFile is not null)
{
    Log.Information("Loaded local development environment from {EnvironmentFile}", localEnvironmentFile);
}

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();
builder.Services.AddControllersWithViews(options =>
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.Configure<CookiePolicyOptions>(options =>
{
    options.CheckConsentNeeded = _ => false;
    options.MinimumSameSitePolicy = SameSiteMode.Lax;
});
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<Journal.Web.Services.CloudinaryImageCleanupService>();
builder.Services.AddHttpClient<
    Journal.Core.IProfileImageUploader,
    Journal.Infrastructure.Storage.CloudinaryProfileImageUploader>(
    client => client.Timeout = TimeSpan.FromSeconds(30));

var authentication = builder.Configuration.GetSection("Authentication");
var authenticationOptions = authentication.Get<AuthenticationServiceOptions>() ?? new();
if (builder.Configuration.GetValue<bool>("ReverseProxy:TrustForwardedHeaders"))
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}
var maximumImageSizeBytes = builder.Configuration.GetValue<long?>("Cloudinary:MaximumImageSizeBytes")
                            ?? 5 * 1024 * 1024;
var maximumImageWidth = builder.Configuration.GetValue<int?>("Cloudinary:MaximumImageWidth") ?? 6000;
var maximumImageHeight = builder.Configuration.GetValue<int?>("Cloudinary:MaximumImageHeight") ?? 6000;
var maximumImagePixels = builder.Configuration.GetValue<long?>("Cloudinary:MaximumImagePixels") ?? 24_000_000;
if (maximumImageSizeBytes is <= 0 or > 10 * 1024 * 1024 ||
    maximumImageWidth <= 0 ||
    maximumImageHeight <= 0 ||
    maximumImagePixels <= 0)
{
    throw new InvalidOperationException(
        "Cloudinary image limits must allow a size of 1 byte to 10 MB and positive image dimensions.");
}

var sessionDays = authenticationOptions.SessionDays;
if (sessionDays != 7 ||
    authenticationOptions.VerificationCodeMinutes != 5 ||
    authenticationOptions.PasswordResetHours != 1 ||
    authenticationOptions.VerificationResendSeconds < 1 ||
    authenticationOptions.MaximumVerificationAttempts < 1 ||
    authenticationOptions.PasswordResetResendMinutes < 1 ||
    authenticationOptions.MaximumLoginFailures < 1 ||
    authenticationOptions.LoginLockoutMinutes < 1 ||
    authenticationOptions.MinimumPasswordLength < 12 ||
    authenticationOptions.MaximumPasswordLength < authenticationOptions.MinimumPasswordLength)
{
    throw new InvalidOperationException(
        "Authentication settings are invalid. Sessions must be 7 days, verification codes 5 minutes, " +
        "password reset links 1 hour, and security limits/password lengths must be positive.");
}

var cookieName = authentication["CookieName"] ?? ".Journal.Auth";
var googleClientId = authentication["Google:ClientId"];
var googleClientSecret = authentication["Google:ClientSecret"];
var googleIsConfigured = !string.IsNullOrWhiteSpace(googleClientId) &&
                         !string.IsNullOrWhiteSpace(googleClientSecret);
if (string.IsNullOrWhiteSpace(googleClientId) != string.IsNullOrWhiteSpace(googleClientSecret))
{
    throw new InvalidOperationException(
        "Configure both Authentication:Google:ClientId and Authentication:Google:ClientSecret, or leave both empty.");
}

ValidateProductionAuthenticationConfiguration(builder.Configuration, builder.Environment, cookieName);

var securePolicy = builder.Environment.IsDevelopment()
    ? CookieSecurePolicy.SameAsRequest
    : CookieSecurePolicy.Always;

var dataProtectionPath = authentication["DataProtectionKeyPath"];
if (!string.IsNullOrWhiteSpace(dataProtectionPath))
{
    Directory.CreateDirectory(dataProtectionPath);
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionPath))
        .SetApplicationName("JournalOfAILawAndHumanRights");
}

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = MainCookieScheme;
        options.DefaultSignInScheme = MainCookieScheme;
        options.DefaultChallengeScheme = MainCookieScheme;
    })
    .AddCookie(MainCookieScheme, options =>
    {
        options.Cookie.Name = cookieName;
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;
        options.Cookie.Path = "/";
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = securePolicy;
        options.LoginPath = "/Identity/Account/Login";
        options.AccessDeniedPath = "/Identity/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromDays(sessionDays);
        options.SlidingExpiration = false;
        options.Events.OnRedirectToLogin = context =>
        {
            if (context.Response.StatusCode == StatusCodes.Status503ServiceUnavailable)
            {
                return Task.CompletedTask;
            }

            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
        options.Events.OnValidatePrincipal = async context =>
        {
            var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            var sessionToken = context.Principal?.FindFirstValue(SessionClaim);
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(sessionToken))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(MainCookieScheme);
                return;
            }

            var authService = context.HttpContext.RequestServices
                .GetRequiredService<IJournalAuthenticationService>();
            SessionValidation? validated;
            try
            {
                validated = await authService.ValidateSessionAsync(
                    sessionToken,
                    context.HttpContext.RequestAborted);
            }
            catch (AuthenticationStoreException exception)
            {
                Log.Error(
                    "Authentication session validation failed ({ExceptionType}).",
                    exception.InnerException?.GetType().Name ?? exception.GetType().Name);
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                context.RejectPrincipal();
                return;
            }

            if (validated is null ||
                !string.Equals(validated.User.Id, userId, StringComparison.Ordinal))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(MainCookieScheme);
                return;
            }

            var principal = CreatePrincipal(validated.User, sessionToken);
            if (HasStaleClaims(context.Principal, principal))
            {
                context.ReplacePrincipal(principal);
                context.ShouldRenew = true;
                context.Properties.ExpiresUtc = new DateTimeOffset(validated.ExpiresAtUtc, TimeSpan.Zero);
                context.Properties.AllowRefresh = false;
            }
        };
    })
    .AddCookie(ExternalCookieScheme, options =>
    {
        options.Cookie.Name = ".Journal.External";
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;
        options.Cookie.Path = "/";
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = securePolicy;
        options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
        options.SlidingExpiration = false;
    });

if (googleIsConfigured)
{
    builder.Services.AddAuthentication()
        .AddOpenIdConnect(GoogleScheme, options =>
        {
            options.Authority = "https://accounts.google.com";
            options.ClientId = googleClientId!;
            options.ClientSecret = googleClientSecret!;
            options.SignInScheme = ExternalCookieScheme;
            options.CallbackPath = "/signin-google";
            options.ResponseType = OpenIdConnectResponseType.Code;
            options.ResponseMode = OpenIdConnectResponseMode.Query;
            options.UsePkce = true;
            options.SaveTokens = false;
            options.GetClaimsFromUserInfoEndpoint = true;
            options.MapInboundClaims = false;
            options.Scope.Clear();
            options.Scope.Add("openid");
            options.Scope.Add("email");
            options.Scope.Add("profile");
            options.ClaimActions.MapUniqueJsonKey("email", "email");
            options.ClaimActions.MapUniqueJsonKey("email_verified", "email_verified");
            options.ClaimActions.MapUniqueJsonKey("given_name", "given_name");
            options.ClaimActions.MapUniqueJsonKey("family_name", "family_name");
            options.ClaimActions.MapUniqueJsonKey("picture", "picture");
            options.CorrelationCookie.SameSite = SameSiteMode.Lax;
            options.CorrelationCookie.SecurePolicy = securePolicy;
            options.NonceCookie.SameSite = SameSiteMode.Lax;
            options.NonceCookie.SecurePolicy = securePolicy;
            options.Events = new OpenIdConnectEvents
            {
                OnTokenValidated = context =>
                {
                    var identity = context.Principal?.Identity as ClaimsIdentity;
                    var subject = identity?.FindFirst("sub")?.Value;
                    var email = identity?.FindFirst("email")?.Value;
                    var verified = identity?.FindFirst("email_verified")?.Value;
                    if (string.IsNullOrWhiteSpace(subject) ||
                        string.IsNullOrWhiteSpace(email) ||
                        !string.Equals(verified, "true", StringComparison.OrdinalIgnoreCase))
                    {
                        context.Fail("The Google account did not provide a verified email identity.");
                    }

                    return Task.CompletedTask;
                },
                OnRemoteFailure = context =>
                {
                    context.HandleResponse();
                    context.Response.Redirect("/Identity/Account/Login?state=google-failed");
                    return Task.CompletedTask;
                }
            };
        });
}

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsJsonAsync(
            new { success = false, message = "Too many requests. Please wait and try again." },
            cancellationToken);
    };

    AddRateLimitPolicy(options, "auth-login", 10, TimeSpan.FromMinutes(5));
    AddRateLimitPolicy(options, "auth-register", 5, TimeSpan.FromHours(1));
    AddRateLimitPolicy(options, "auth-verification", 8, TimeSpan.FromMinutes(5));
    AddRateLimitPolicy(options, "auth-password-reset", 3, TimeSpan.FromMinutes(15));
    AddRateLimitPolicy(options, "auth-google", 10, TimeSpan.FromMinutes(5));
    AddRateLimitPolicy(options, "profile-image-upload", 8, TimeSpan.FromMinutes(10));
    AddRateLimitPolicy(options, "reviewer-application", 4, TimeSpan.FromHours(1));
});

var app = builder.Build();

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});
app.UseRouting();
app.UseCookiePolicy();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapStaticAssets();
app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();

ClaimsPrincipal CreatePrincipal(AuthUser user, string sessionToken)
{
    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, user.Id),
        new(ClaimTypes.Name, $"{user.FirstName} {user.LastName}".Trim()),
        new(ClaimTypes.Email, user.Email),
        new("given_name", user.FirstName),
        new("family_name", user.LastName),
        new(SessionClaim, sessionToken),
        new(SecurityVersionClaim, user.SecurityVersion.ToString(System.Globalization.CultureInfo.InvariantCulture))
    };
    claims.AddRange(JournalRoles.GetAssignedRoles(user).Select(role => new Claim(ClaimTypes.Role, role)));
    var profileImageUrl = user.ProfileImage?.SecureUrl ?? user.ProfileImageUrl;
    if (!string.IsNullOrWhiteSpace(profileImageUrl))
    {
        claims.Add(new Claim(ProfileImageClaim, profileImageUrl));
    }

    return new ClaimsPrincipal(new ClaimsIdentity(claims, MainCookieScheme));
}

bool HasStaleClaims(ClaimsPrincipal? current, ClaimsPrincipal replacement)
{
    if (current is null)
    {
        return true;
    }

    foreach (var claimType in new[]
             {
                 ClaimTypes.NameIdentifier, ClaimTypes.Name, ClaimTypes.Email,
                 "given_name", "family_name", SessionClaim, SecurityVersionClaim, ProfileImageClaim
             })
    {
        if (!string.Equals(
                current.FindFirstValue(claimType),
                replacement.FindFirstValue(claimType),
                StringComparison.Ordinal))
        {
            return true;
        }
    }

    return !current.FindAll(ClaimTypes.Role).Select(claim => claim.Value)
        .SequenceEqual(replacement.FindAll(ClaimTypes.Role).Select(claim => claim.Value), StringComparer.Ordinal);
}

static void AddRateLimitPolicy(
    RateLimiterOptions options,
    string policyName,
    int permitLimit,
    TimeSpan window)
{
    options.AddPolicy(policyName, context =>
    {
        var client = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            client,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });
}

static void ValidateProductionAuthenticationConfiguration(
    IConfiguration configuration,
    IHostEnvironment environment,
    string cookieName)
{
    if (environment.IsDevelopment())
    {
        return;
    }

    var missing = new List<string>();
    var baseUrl = configuration["APP_BASE_URL"];
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var publicUri) ||
        !string.Equals(publicUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
    {
        missing.Add("APP_BASE_URL (an absolute HTTPS URL)");
    }
    if (!cookieName.StartsWith("__Host-", StringComparison.Ordinal))
    {
        missing.Add("Authentication:CookieName (must use the __Host- prefix)");
    }
    if (string.IsNullOrWhiteSpace(configuration["Authentication:DataProtectionKeyPath"]))
    {
        missing.Add("Authentication:DataProtectionKeyPath (persistent shared key-ring path)");
    }
    var mongoConnectionString = configuration["MongoDB:ConnectionString"];
    var usableMongoConnection = false;
    if (!string.IsNullOrWhiteSpace(mongoConnectionString))
    {
        try
        {
            var mongoUrl = MongoDB.Driver.MongoUrl.Create(mongoConnectionString);
            var mongoHost = mongoUrl.Server.Host;
            var isLoopback = string.Equals(mongoHost, "localhost", StringComparison.OrdinalIgnoreCase);
            if (System.Net.IPAddress.TryParse(mongoHost, out var address))
            {
                isLoopback |= System.Net.IPAddress.IsLoopback(address);
            }

            usableMongoConnection = !isLoopback;
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            usableMongoConnection = false;
        }
    }
    if (!usableMongoConnection)
    {
        missing.Add("MongoDB:ConnectionString (valid non-loopback production MongoDB connection string)");
    }
    if (string.IsNullOrWhiteSpace(configuration["MongoDB:DatabaseName"]))
    {
        missing.Add("MongoDB:DatabaseName");
    }
    if (string.IsNullOrWhiteSpace(configuration["Authentication:Google:ClientId"]) ||
        string.IsNullOrWhiteSpace(configuration["Authentication:Google:ClientSecret"]))
    {
        missing.Add("Authentication:Google:ClientId and Authentication:Google:ClientSecret");
    }
    foreach (var key in new[]
             {
                 "Smtp:Host", "Smtp:Username", "Smtp:Password", "Smtp:FromAddress"
             })
    {
        if (string.IsNullOrWhiteSpace(configuration[key]))
        {
            missing.Add(key);
        }
    }
    if (!int.TryParse(configuration["Smtp:Port"], out var smtpPort) || smtpPort is < 1 or > 65535)
    {
        missing.Add("Smtp:Port (valid TCP port)");
    }
    if (!MailAddress.TryCreate(configuration["Smtp:FromAddress"], out _))
    {
        missing.Add("Smtp:FromAddress (valid email address)");
    }
    if (!string.Equals(configuration["Smtp:Security"], "StartTls", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(configuration["Smtp:Security"], "SslOnConnect", StringComparison.OrdinalIgnoreCase))
    {
        missing.Add("Smtp:Security (StartTls or SslOnConnect)");
    }

    if (missing.Count > 0)
    {
        throw new InvalidOperationException(
            "Authentication startup configuration is incomplete: " + string.Join(", ", missing));
    }
}

static string? LoadLocalEnvironment()
{
    var activeEnvironment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
                            ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
    if (activeEnvironment is not null &&
        !string.Equals(activeEnvironment, Environments.Development, StringComparison.OrdinalIgnoreCase))
    {
        return null;
    }

    var envPath = new[]
    {
        Directory.GetCurrentDirectory(),
        AppContext.BaseDirectory
    }
        .SelectMany(AncestorDirectories)
        .Select(directory => Path.Combine(directory, ".env"))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .FirstOrDefault(File.Exists);

    if (envPath is null)
    {
        return null;
    }

    var lines = File.ReadAllLines(envPath);
    if (activeEnvironment is null)
    {
        var declaredEnvironment = lines
            .Select(ParseEnvironmentEntry)
            .FirstOrDefault(entry => entry is not null &&
                entry.Value.Key is ("DOTNET_ENVIRONMENT" or "ASPNETCORE_ENVIRONMENT"))
            ?.Value;
        if (!string.Equals(declaredEnvironment, Environments.Development, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
    }

    foreach (var rawLine in lines)
    {
        var entry = ParseEnvironmentEntry(rawLine);
        if (entry is null)
        {
            continue;
        }

        if (Environment.GetEnvironmentVariable(entry.Value.Key, EnvironmentVariableTarget.Process) is null)
        {
            Environment.SetEnvironmentVariable(
                entry.Value.Key,
                entry.Value.Value,
                EnvironmentVariableTarget.Process);
        }
    }

    return envPath;
}

static IEnumerable<string> AncestorDirectories(string path)
{
    DirectoryInfo? directory = new(path);
    while (directory is not null)
    {
        yield return directory.FullName;
        directory = directory.Parent;
    }
}

static (string Key, string Value)? ParseEnvironmentEntry(string rawLine)
{
    var line = rawLine.Trim();
    if (line.Length == 0 || line.StartsWith('#'))
    {
        return null;
    }

    var separatorIndex = line.IndexOf('=');
    if (separatorIndex <= 0)
    {
        return null;
    }

    var key = line[..separatorIndex].Trim();
    var value = line[(separatorIndex + 1)..].Trim().Trim('"', '\'');
    return string.IsNullOrEmpty(key) ? null : (key, value);
}
