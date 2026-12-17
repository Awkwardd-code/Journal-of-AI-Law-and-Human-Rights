using System.Security.Claims;
using System.Net.Mail;
using Journal.Application.Authentication;
using Journal.Core;
using Journal.Core.Authentication;
using Journal.Infrastructure.Storage;
using Journal.Web.Models;
using Journal.Web.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MongoDB.Driver;

namespace Journal.Web.Areas.Identity.Controllers;

[Area("Identity")]
public sealed class AccountController : Controller
{
    private const long MaximumProfileImageRequestBytes = 11 * 1024 * 1024;
    private const string ResetInstructionsMessage =
        "If an eligible account exists, password reset instructions will be sent. Accounts created with Google should use Google sign-in.";
    private readonly IJournalAuthenticationService _authenticationService;
    private readonly IProfileImageUploader _profileImageUploader;
    private readonly ICloudinaryImageCleanupRepository _imageCleanupRepository;
    private readonly IManuscriptRepository _manuscripts;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        IJournalAuthenticationService authenticationService,
        IProfileImageUploader profileImageUploader,
        ICloudinaryImageCleanupRepository imageCleanupRepository,
        IManuscriptRepository manuscripts,
        IConfiguration configuration,
        ILogger<AccountController> logger)
    {
        _authenticationService = authenticationService;
        _profileImageUploader = profileImageUploader;
        _imageCleanupRepository = imageCleanupRepository;
        _manuscripts = manuscripts;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null, string? state = null)
    {
        SetGoogleAvailability();
        ViewData["LoginState"] = state;
        return View(new LoginAccountViewModel { ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null });
    }

    [HttpPost]
    [EnableRateLimiting("auth-login")]
    public async Task<IActionResult> Login(LoginAccountViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return JsonError("invalid-input", "Enter a valid email address and password.", StatusCodes.Status400BadRequest);
        }

        try
        {
            var result = await _authenticationService.LoginAsync(model.Email, model.Password, cancellationToken);
            if (!result.Succeeded || result.Value is null)
            {
                var (code, message) = GetLoginError(result.Code);
                return JsonError(code, message, result.Code == AuthResultCode.InvalidInput
                    ? StatusCodes.Status400BadRequest
                    : StatusCodes.Status401Unauthorized);
            }

            await SignInAsync(result.Value);
            return Json(new
            {
                success = true,
                redirectUrl = SafeRedirectUrl(model.ReturnUrl, result.Value.User)
            });
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("login", exception);
            return StoreUnavailable();
        }
    }

    [HttpGet]
    public IActionResult Register()
    {
        SetGoogleAvailability();
        return View(new RegisterAccountViewModel());
    }

    [HttpPost]
    [EnableRateLimiting("auth-register")]
    public async Task<IActionResult> Register(
        RegisterAccountViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return JsonError("invalid-input", "Review the required account details and password requirements.",
                StatusCodes.Status400BadRequest);
        }

        try
        {
            var result = await _authenticationService.RegisterAsync(
                new RegistrationInput(
                    model.FirstName,
                    model.LastName,
                    model.Email,
                    model.Password,
                    model.ConfirmPassword,
                    model.Affiliation,
                    model.Designation,
                    model.Country,
                    model.ResearchInterests,
                    model.NewsletterConsent),
                cancellationToken);

            if (result.Code is AuthResultCode.Success or AuthResultCode.VerificationPending)
            {
                return Json(new
                {
                    success = true,
                    verificationRequired = true,
                    email = model.Email.Trim(),
                    expiresAtUtc = result.Value?.ExpiresAtUtc,
                    resendAllowedAfterUtc = result.Value?.ResendAllowedAfterUtc,
                    message = result.Code == AuthResultCode.Success
                        ? "A verification code has been sent to your email address."
                        : "A verification may already be in progress. Enter the code sent earlier or request a resend."
                });
            }

            return result.Code switch
            {
                AuthResultCode.EmailAlreadyRegistered => JsonError(
                    "email-already-registered",
                    "An account already uses this email address. Sign in or reset its password.",
                    StatusCodes.Status409Conflict),
                AuthResultCode.EmailUnavailable => JsonError(
                    "email-unavailable",
                    "The verification email could not be sent. No account was created; try again later.",
                    StatusCodes.Status503ServiceUnavailable),
                AuthResultCode.TooManyVerificationAttempts => JsonError(
                    "verification-locked",
                    "Too many incorrect verification attempts. Wait for the current code to expire before registering again.",
                    StatusCodes.Status429TooManyRequests),
                _ => JsonError(
                    "invalid-input",
                    "Review the required account details and password requirements.",
                    StatusCodes.Status400BadRequest)
            };
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("registration", exception);
            return StoreUnavailable();
        }
    }

    [HttpPost]
    [EnableRateLimiting("auth-verification")]
    public async Task<IActionResult> VerifyEmail(
        VerificationCodeViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return JsonError("invalid-code", "Enter the eight-character code from your email.",
                StatusCodes.Status400BadRequest);
        }

        try
        {
            var result = await _authenticationService.VerifyEmailAsync(
                model.Email,
                model.Code,
                cancellationToken);
            if (!result.Succeeded || result.Value is null)
            {
                var (code, message) = result.Code switch
                {
                    AuthResultCode.InvalidVerificationCode =>
                        ("invalid-code", "That code could not be verified. Check it and try again."),
                    AuthResultCode.TooManyVerificationAttempts =>
                        ("attempt-limit", "Too many incorrect attempts. Request a new verification code."),
                    AuthResultCode.EmailAlreadyRegistered =>
                        ("email-already-registered", "An account already uses this email address."),
                    _ => ("code-expired", "That code has expired or has already been used. Request a new one.")
                };
                return JsonError(code, message, StatusCodes.Status400BadRequest);
            }

            await SignInAsync(result.Value);
            return Json(new
            {
                success = true,
                redirectUrl = SafeRedirectUrl(null, result.Value.User)
            });
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("email verification", exception);
            return StoreUnavailable();
        }
    }

    [HttpPost]
    [EnableRateLimiting("auth-verification")]
    public async Task<IActionResult> ResendVerificationCode(
        ForgotPasswordViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return JsonError("invalid-email", "Enter the email address used for registration.",
                StatusCodes.Status400BadRequest);
        }
        if (!IsEmailDeliveryConfigured())
        {
            _logger.LogError("Verification resend is unavailable because SMTP is not configured.");
            return StoreUnavailable();
        }

        try
        {
            var result = await _authenticationService.ResendVerificationCodeAsync(model.Email, cancellationToken);
            if (result.Code == AuthResultCode.EmailUnavailable)
                _logger.LogError("Verification resend email delivery failed.");

            return Json(new
            {
                success = true,
                expiresAtUtc = result.Value?.ExpiresAtUtc,
                resendAllowedAfterUtc = result.Value?.ResendAllowedAfterUtc,
                message = "If verification is pending, a new code has been sent or can be requested when the cooldown ends."
            });
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("verification resend", exception);
            return StoreUnavailable();
        }
    }

    [HttpGet]
    public IActionResult ForgotPassword() => View(new ForgotPasswordViewModel());

    [HttpPost]
    [EnableRateLimiting("auth-password-reset")]
    public async Task<IActionResult> ForgotPassword(
        ForgotPasswordViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return JsonError("invalid-email", "Enter a valid email address.", StatusCodes.Status400BadRequest);
        }
        if (!IsEmailDeliveryConfigured())
        {
            _logger.LogError("Password recovery is unavailable because SMTP is not configured.");
            return StoreUnavailable();
        }

        var publicBaseUrl = GetPublicBaseUrl();
        if (publicBaseUrl is null)
        {
            _logger.LogError("Password recovery is unavailable because APP_BASE_URL is not configured.");
            return StoreUnavailable();
        }

        try
        {
            await _authenticationService.RequestPasswordResetAsync(
                model.Email,
                publicBaseUrl,
                cancellationToken);
        }
        catch (EmailDeliveryException exception)
        {
            _logger.LogError("Password reset email delivery failed ({ExceptionType}).",
                exception.InnerException?.GetType().Name ?? exception.GetType().Name);
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("password recovery", exception);
            return StoreUnavailable();
        }

        return Json(new { success = true, message = ResetInstructionsMessage });
    }

    [HttpGet]
    public async Task<IActionResult> ResetPassword(string? token, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        try
        {
            var isValid = !string.IsNullOrWhiteSpace(token) &&
                          await _authenticationService.IsPasswordResetTokenValidAsync(token, cancellationToken);
            Response.StatusCode = isValid ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest;
            ViewData["ResetNotice"] = isValid
                ? null
                : "This reset link is invalid, expired, or has already been used. Request a new link.";
            return View(new ResetPasswordViewModel
            {
                Token = isValid ? token! : "",
                CanReset = isValid
            });
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("reset link validation", exception);
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            ViewData["ResetNotice"] = "Password recovery is temporarily unavailable. Try again later.";
            return View(new ResetPasswordViewModel());
        }
    }

    [HttpPost]
    [EnableRateLimiting("auth-password-reset")]
    public async Task<IActionResult> ResetPassword(
        ResetPasswordViewModel model,
        CancellationToken cancellationToken)
    {
        if (!model.CanReset || !ModelState.IsValid)
        {
            return JsonError("invalid-reset", "The reset link or new password is invalid.",
                StatusCodes.Status400BadRequest);
        }

        try
        {
            var result = await _authenticationService.ResetPasswordAsync(
                model.Token,
                model.NewPassword,
                model.ConfirmPassword,
                cancellationToken);
            return result.Code switch
            {
                AuthResultCode.PasswordReset => Json(new
                {
                    success = true,
                    redirectUrl = Url.Action(nameof(Login), "Account", new { area = "Identity", state = "password-reset" })
                }),
                AuthResultCode.InvalidInput => JsonError("invalid-password",
                    "Use a password that meets the displayed requirements and ensure both entries match.",
                    StatusCodes.Status400BadRequest),
                _ => JsonError("invalid-reset", "The reset link is invalid, expired, or already used.",
                    StatusCodes.Status400BadRequest)
            };
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("password reset", exception);
            return StoreUnavailable();
        }
    }

    [HttpPost]
    [EnableRateLimiting("auth-google")]
    public IActionResult ExternalLogin(string? provider, string? returnUrl)
    {
        if (!string.Equals(provider, AuthSchemes.Google, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(_configuration["Authentication:Google:ClientId"]) ||
            string.IsNullOrWhiteSpace(_configuration["Authentication:Google:ClientSecret"]))
        {
            return RedirectToAction(nameof(Login), new { state = "google-unavailable" });
        }

        var safeReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        var callbackUrl = Url.Action(
            nameof(ExternalLoginCallback),
            "Account",
            new { area = "Identity", returnUrl = safeReturnUrl });
        return Challenge(
            new AuthenticationProperties { RedirectUri = callbackUrl },
            AuthSchemes.Google);
    }

    [HttpGet]
    public async Task<IActionResult> ExternalLoginCallback(string? returnUrl, CancellationToken cancellationToken)
    {
        var external = await HttpContext.AuthenticateAsync(AuthSchemes.ExternalCookie);
        await HttpContext.SignOutAsync(AuthSchemes.ExternalCookie);
        if (!external.Succeeded || external.Principal is null)
        {
            return RedirectToAction(nameof(Login), new { state = "google-failed" });
        }

        var identity = external.Principal.Identity as ClaimsIdentity;
        var subject = identity?.FindFirst("sub")?.Value;
        var email = identity?.FindFirst("email")?.Value;
        var emailVerified = string.Equals(
            identity?.FindFirst("email_verified")?.Value,
            "true",
            StringComparison.OrdinalIgnoreCase);
        var profile = new GoogleProfile(
            subject ?? "",
            email ?? "",
            emailVerified,
            identity?.FindFirst("given_name")?.Value,
            identity?.FindFirst("family_name")?.Value,
            identity?.FindFirst("picture")?.Value);

        try
        {
            var result = await _authenticationService.SignInWithGoogleAsync(profile, cancellationToken);
            if (!result.Succeeded || result.Value is null)
            {
                return RedirectToAction(nameof(Login), new { state = GoogleState(result.Code) });
            }

            await SignInAsync(result.Value);
            return LocalRedirect(SafeRedirectUrl(returnUrl, result.Value.User));
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("Google sign-in", exception);
            return RedirectToAction(nameof(Login), new { state = "service-unavailable" });
        }
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var sessionToken = User.FindFirstValue(AuthClaims.SessionId);
        try
        {
            if (!string.IsNullOrWhiteSpace(userId) && !string.IsNullOrWhiteSpace(sessionToken))
            {
                await _authenticationService.RevokeSessionAsync(userId, sessionToken, cancellationToken);
            }
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("logout", exception);
            await HttpContext.SignOutAsync(AuthSchemes.Cookie);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                success = false,
                message = "Signed out on this device, but server-side session revocation could not be confirmed."
            });
        }

        await HttpContext.SignOutAsync(AuthSchemes.Cookie);
        return RedirectToAction(nameof(SignedOut));
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Manage(string? section, CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";
        var activeSection = section is "profile" or "notifications" or "privacy" or "security" or "danger"
            ? section
            : "general";
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        try
        {
            var user = await _authenticationService.GetAccountAsync(userId, cancellationToken);
            if (user is null)
            {
                return Unauthorized();
            }

            return View(new ManageAccountViewModel
            {
                Email = user.Email,
                Role = string.Join(", ", JournalRoles.GetAssignedRoles(user)),
                ProfileImageUrl = user.ProfileImage?.SecureUrl ?? user.ProfileImageUrl,
                Preferences = user.Preferences ?? new(),
                Section = activeSection,
                IsGoogleOnlyAccount = string.IsNullOrEmpty(user.PasswordHash),
                Profile = new UpdateAccountProfileViewModel
                {
                    FirstName = user.FirstName,
                    LastName = user.LastName,
                    Affiliation = user.Affiliation,
                    Designation = user.Designation,
                    Country = user.Country,
                    ResearchInterests = user.ResearchInterests
                }
            });
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("account management", exception);
            return StoreUnavailable();
        }
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Profile(string? workspace, CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        try
        {
            var user = await _authenticationService.GetAccountAsync(userId, cancellationToken);
            if (user is null)
            {
                return Unauthorized();
            }

            var selectedWorkspace = ResolveWorkspace(workspace, user);
            if (selectedWorkspace is null)
            {
                return Forbid();
            }

            var model = await BuildWorkspaceProfileAsync(user, selectedWorkspace, null, cancellationToken);
            SetProfilePage(selectedWorkspace);
            ViewData["ProfileSaved"] = TempData["ProfileSaved"];
            return View("Profile", model);
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("workspace profile", exception);
            return StoreUnavailable();
        }
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("profile-image-upload")]
    [RequestSizeLimit(MaximumProfileImageRequestBytes)]
    public async Task<IActionResult> SaveWorkspaceProfile(
        string workspace,
        WorkspaceProfileFormViewModel profile,
        IFormFile? profileImage,
        bool removeProfileImage,
        CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";
        var isAjaxRequest = IsAjaxRequest();
        ImageAsset? uploadedImage = null;
        var imagePersisted = false;
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var sessionToken = User.FindFirstValue(AuthClaims.SessionId);
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(sessionToken))
        {
            return Unauthorized();
        }

        try
        {
            var user = await _authenticationService.GetAccountAsync(userId, cancellationToken);
            if (user is null)
            {
                return Unauthorized();
            }

            var selectedWorkspace = ResolveWorkspace(workspace, user);
            if (selectedWorkspace is null)
            {
                return Forbid();
            }

            var maximumImageBytes = _configuration.GetValue<long?>("Cloudinary:MaximumImageSizeBytes")
                                   ?? 5 * 1024 * 1024;
            if (maximumImageBytes is <= 0 or > 10 * 1024 * 1024)
            {
                throw new InvalidOperationException(
                    "Cloudinary:MaximumImageSizeBytes must be between 1 byte and 10 MB.");
            }

            if (profileImage is { Length: 0 })
            {
                ModelState.AddModelError("profileImage", "The selected image is empty.");
            }
            else if (profileImage is not null && profileImage.Length > maximumImageBytes)
            {
                ModelState.AddModelError(
                    "profileImage",
                    $"Choose an image up to {maximumImageBytes / (1024 * 1024)} MB.");
            }

            if (profileImage is not null && removeProfileImage)
            {
                ModelState.AddModelError(
                    "profileImage",
                    "Choose a new picture or remove the current picture, not both.");
            }

            var imageUploadFailed = false;
            if (ModelState.IsValid && profileImage is not null)
            {
                string? mediaType;
                await using (var probe = profileImage.OpenReadStream())
                {
                    mediaType = await DetectProfileImageMediaTypeAsync(probe, cancellationToken);
                }

                if (mediaType is null)
                {
                    ModelState.AddModelError(
                        "profileImage",
                        "The selected file is not a supported JPEG, PNG, or WebP image.");
                }
                else
                {
                    try
                    {
                        await using var stream = profileImage.OpenReadStream();
                        uploadedImage = await _profileImageUploader.UploadAsync(
                            stream,
                            mediaType,
                            BuildProfileImageFolder(selectedWorkspace),
                            cancellationToken);
                    }
                    catch (ProfileImageUploadException exception)
                    {
                        _logger.LogWarning(
                            "Profile image upload failed ({ExceptionType}).",
                            exception.GetType().Name);
                        ModelState.AddModelError("profileImage", exception.Message);
                        imageUploadFailed = true;
                    }
                }
            }

            if (ModelState.IsValid)
            {
                var previousImage = user.ProfileImage;
                var updateProfileImage = profileImage is not null || removeProfileImage;
                var profileImageUrl = updateProfileImage
                    ? uploadedImage?.SecureUrl
                    : user.ProfileImage?.SecureUrl ?? user.ProfileImageUrl;
                var result = await _authenticationService.UpdateWorkspaceProfileAsync(
                    userId,
                    new ProfileUpdate(
                        profile.FirstName,
                        profile.LastName,
                        profile.Affiliation,
                        profile.Designation,
                        profile.Country,
                        profile.ResearchInterests,
                        profileImageUrl,
                        profile.PhoneNumber,
                        profile.WebsiteUrl,
                        profile.LinkedInUrl,
                        profile.Biography,
                        profile.OrcidId,
                        profile.PreferredLanguage,
                        profile.TimeZone,
                        updateProfileImage,
                        uploadedImage),
                    cancellationToken);
                if (result.Succeeded && result.Value is not null)
                {
                    imagePersisted = true;
                    var currentTicket = await HttpContext.AuthenticateAsync(AuthSchemes.Cookie);
                    await HttpContext.SignInAsync(
                        AuthSchemes.Cookie,
                        CreatePrincipal(result.Value, sessionToken),
                        new AuthenticationProperties
                        {
                            IsPersistent = true,
                            AllowRefresh = false,
                            ExpiresUtc = currentTicket.Properties?.ExpiresUtc
                        });
                    if (previousImage is not null &&
                        !string.Equals(
                            previousImage.PublicId,
                            result.Value.ProfileImage?.PublicId,
                            StringComparison.Ordinal))
                    {
                        await CleanupImageIfUnreferencedAsync(previousImage);
                    }

                    TempData["ProfileSaved"] = "Your profile has been updated.";
                    if (isAjaxRequest)
                    {
                        return Json(new
                        {
                            success = true,
                            message = "Your profile and profile picture have been saved.",
                            redirectUrl = Url.Action(
                                nameof(Profile),
                                new { workspace = selectedWorkspace })
                        });
                    }

                    return RedirectToAction(nameof(Profile), new { workspace = selectedWorkspace });
                }

                if (uploadedImage is not null)
                {
                    await CleanupImageOrEnqueueAsync(uploadedImage);
                    uploadedImage = null;
                }

                if (result.Code == AuthResultCode.AccountUnavailable)
                {
                    await HttpContext.SignOutAsync(AuthSchemes.Cookie);
                    return Unauthorized();
                }

                ModelState.AddModelError(
                    string.Empty,
                    "Some profile details are invalid. Review the image and website URLs, then try again.");
            }

            profile.ProfileImageUrl = removeProfileImage
                ? null
                : user.ProfileImage?.SecureUrl ?? user.ProfileImageUrl;
            var model = await BuildWorkspaceProfileAsync(user, selectedWorkspace, profile, cancellationToken);
            SetProfilePage(selectedWorkspace);
            return ProfileValidationFailure(
                model,
                isAjaxRequest,
                imageUploadFailed ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status400BadRequest);
        }
        catch (OperationCanceledException)
        {
            if (uploadedImage is not null && !imagePersisted)
            {
                await CleanupImageOrEnqueueAsync(uploadedImage);
            }

            throw;
        }
        catch (AuthenticationStoreException exception)
        {
            if (uploadedImage is not null && !imagePersisted)
            {
                await CleanupImageOrEnqueueAsync(uploadedImage);
            }

            LogStoreFailure("workspace profile update", exception);
            return StoreUnavailable();
        }
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> ActiveSessions(CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var sessionToken = User.FindFirstValue(AuthClaims.SessionId);
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(sessionToken))
        {
            return Unauthorized();
        }

        try
        {
            var sessions = await _authenticationService.GetActiveSessionsAsync(
                userId,
                sessionToken,
                cancellationToken);
            return Json(new { success = true, sessions });
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("active session listing", exception);
            return StoreUnavailable();
        }
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> RevokeSession(string? sessionId, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var currentToken = User.FindFirstValue(AuthClaims.SessionId);
        if (string.IsNullOrWhiteSpace(userId) ||
            string.IsNullOrWhiteSpace(currentToken) ||
            string.IsNullOrWhiteSpace(sessionId))
        {
            return JsonError("invalid-session", "The requested session could not be revoked.",
                StatusCodes.Status400BadRequest);
        }

        try
        {
            var sessions = await _authenticationService.GetActiveSessionsAsync(
                userId,
                currentToken,
                cancellationToken);
            var isCurrent = sessions.Any(x =>
                string.Equals(x.SessionId, sessionId, StringComparison.Ordinal) && x.IsCurrent);
            var revoked = await _authenticationService.RevokeSessionByIdAsync(userId, sessionId, cancellationToken);
            if (revoked && isCurrent)
            {
                await HttpContext.SignOutAsync(AuthSchemes.Cookie);
            }

            return Json(new { success = revoked });
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("session revocation", exception);
            return StoreUnavailable();
        }
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> RevokeAllSessions(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        try
        {
            await _authenticationService.RevokeAllSessionsAsync(userId, cancellationToken);
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("revoke all sessions", exception);
            await HttpContext.SignOutAsync(AuthSchemes.Cookie);
            return StoreUnavailable();
        }

        await HttpContext.SignOutAsync(AuthSchemes.Cookie);
        return Json(new { success = true, redirectUrl = Url.Action(nameof(Login)) });
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> UpdateProfile(
        UpdateAccountProfileViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return JsonError("invalid-profile", "Review the profile fields and try again.",
                StatusCodes.Status400BadRequest);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var sessionToken = User.FindFirstValue(AuthClaims.SessionId);
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(sessionToken))
        {
            return Unauthorized();
        }

        try
        {
            var result = await _authenticationService.UpdateProfileAsync(
                userId,
                new ProfileUpdate(
                    model.FirstName,
                    model.LastName,
                    model.Affiliation,
                    model.Designation,
                    model.Country,
                    model.ResearchInterests),
                cancellationToken);
            if (!result.Succeeded || result.Value is null)
            {
                return JsonError("invalid-profile", "Review the profile fields and try again.",
                    StatusCodes.Status400BadRequest);
            }

            var currentTicket = await HttpContext.AuthenticateAsync(AuthSchemes.Cookie);
            var principal = CreatePrincipal(result.Value, sessionToken);
            await HttpContext.SignInAsync(
                AuthSchemes.Cookie,
                principal,
                new AuthenticationProperties
                {
                    IsPersistent = true,
                    AllowRefresh = false,
                    ExpiresUtc = currentTicket.Properties?.ExpiresUtc
                });
            return Json(new { success = true, message = "Your profile has been updated." });
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("profile update", exception);
            return StoreUnavailable();
        }
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> UpdatePreferences(
        AccountPreferences model,
        string? section,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        try
        {
            var result = await _authenticationService.UpdatePreferencesAsync(userId, model, cancellationToken);
            if (!result.Succeeded)
            {
                return JsonError("preferences-unavailable", "Your preferences could not be saved. Try again.",
                    StatusCodes.Status400BadRequest);
            }

            var returnUrl = Url.Action(nameof(Manage), new { section = section ?? "profile" });
            return Json(new { success = true, message = "Your preferences have been saved.", redirectUrl = returnUrl });
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("account preferences update", exception);
            return StoreUnavailable();
        }
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> ChangePassword(
        ChangeAccountPasswordViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return JsonError("invalid-password", "Review the password fields and try again.",
                StatusCodes.Status400BadRequest);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        try
        {
            var result = await _authenticationService.ChangePasswordAsync(
                userId,
                new PasswordChange(model.CurrentPassword, model.NewPassword, model.ConfirmPassword),
                cancellationToken);
            if (result.Code == AuthResultCode.PasswordChanged)
            {
                await HttpContext.SignOutAsync(AuthSchemes.Cookie);
                return Json(new
                {
                    success = true,
                    redirectUrl = Url.Action(nameof(Login), new { state = "password-reset" })
                });
            }

            return result.Code switch
            {
                AuthResultCode.InvalidCredentials => JsonError(
                    "incorrect-current-password", "The current password is incorrect.", StatusCodes.Status400BadRequest),
                AuthResultCode.GoogleOnlyAccount => JsonError(
                    "google-only-account", "This account uses Google sign-in and has no journal password to change.",
                    StatusCodes.Status400BadRequest),
                AuthResultCode.InvalidInput => JsonError(
                    "invalid-password", "Use a password meeting the displayed requirements and ensure both entries match.",
                    StatusCodes.Status400BadRequest),
                _ => JsonError("account-unavailable", "The account is unavailable. Sign in again and retry.",
                    StatusCodes.Status400BadRequest)
            };
        }
        catch (AuthenticationStoreException exception)
        {
            LogStoreFailure("password change", exception);
            return StoreUnavailable();
        }
    }

    [HttpGet]
    public IActionResult AccessDenied() => RenderStatus(new AuthStatusPageModel(
        "Account access",
        "Access restricted",
        "Your account does not have permission to open this workspace.",
        "!",
        "warning",
        "If you believe this is an error, contact journal support.",
        [
            new("Return to sign in", "/Identity/Account/Login", true),
            new("Return to the journal", "/")
        ]));

    [HttpGet]
    public IActionResult EmailVerification(string? state) => RenderStatus(new AuthStatusPageModel(
        "Email verification",
        string.Equals(state, "verified", StringComparison.OrdinalIgnoreCase)
            ? "Email address verified"
            : "Verify your email address",
        "Use the eight-character code sent to your registered email address to finish creating your account.",
        "i",
        "info",
        "Verification codes expire after five minutes and can be requested again after the resend cooldown.",
        [
            new("Return to sign in", "/Identity/Account/Login", true),
            new("Contact support", "/contact")
        ]));

    [HttpGet]
    public IActionResult VerificationCode() => RenderStatus(new AuthStatusPageModel(
        "Account security",
        "Additional verification is not enabled",
        "This journal account currently uses email verification and secure password authentication. Two-factor authentication is not enabled.",
        "i",
        "info",
        "Never share a password or email verification code with anyone.",
        [new("Return to sign in", "/Identity/Account/Login", true)]));

    [HttpGet]
    public IActionResult TwoFactor() => VerificationCode();

    [HttpGet]
    public IActionResult AccountActivation(string? state) => RenderStatus(new AuthStatusPageModel(
        "Account status",
        "Account activation is not available",
        "Account eligibility is handled through the email verification and journal access workflows.",
        "i",
        "info",
        "No separate activation link is required.",
        [
            new("Return to sign in", "/Identity/Account/Login", true),
            new("Contact support", "/contact")
        ]));

    [HttpGet]
    public IActionResult AccountLocked() => RenderStatus(new AuthStatusPageModel(
        "Account access",
        "Account temporarily locked",
        "Too many unsuccessful sign-in attempts have temporarily locked this account. Wait before trying again.",
        "!",
        "warning",
        "For account assistance, contact journal support.",
        [
            new("Return to sign in", "/Identity/Account/Login", true),
            new("Contact support", "/contact")
        ]));

    [HttpGet]
    public IActionResult SessionExpired() => RenderStatus(new AuthStatusPageModel(
        "Account security",
        "Your session has expired",
        "Sign in again to continue to your journal account.",
        "i",
        "info",
        "Journal sessions expire after seven days and can be revoked from account security controls.",
        [
            new("Sign in again", "/Identity/Account/Login", true),
            new("Return to the journal", "/")
        ]));

    [HttpGet]
    public IActionResult SignedOut() => RenderStatus(new AuthStatusPageModel(
        "Journal account",
        "You have been signed out",
        "Your current journal session has been closed.",
        "i",
        "info",
        "If you used a shared device, close the browser window when you are finished.",
        [
            new("Sign in again", "/Identity/Account/Login", true),
            new("Explore latest research", "/articles"),
            new("Return to the journal", "/")
        ]));

    [HttpGet]
    public IActionResult RegistrationComplete() => RenderStatus(new AuthStatusPageModel(
        "Registration",
        "Check your email",
        "A verification code has been sent to the email address you entered. Enter it to activate your account.",
        "i",
        "info",
        "The code expires after five minutes. Check your spam folder if it does not arrive.",
        [new("Return to sign in", "/Identity/Account/Login", true)]));

    [HttpGet]
    public IActionResult PasswordResetComplete() => RenderStatus(new AuthStatusPageModel(
        "Password recovery",
        "Your password has been updated",
        "Your password was reset successfully. You can now sign in with the new password.",
        "i",
        "info",
        "Other active sessions were revoked as a security precaution.",
        [new("Return to sign in", "/Identity/Account/Login", true)]));

    [HttpGet]
    public IActionResult EditorAccess() => View();

    [HttpGet]
    public IActionResult AuthenticationError() => RenderStatus(new AuthStatusPageModel(
        "Account support",
        "We could not complete that account action",
        "Try again later. If the problem continues, contact the journal for assistance.",
        "!",
        "warning",
        "No internal account or provider details are shown on this page.",
        [
            new("Return to sign in", "/Identity/Account/Login", true),
            new("Contact support", "/contact")
        ]));

    private async Task<WorkspaceProfileViewModel> BuildWorkspaceProfileAsync(
        AuthUser user,
        string workspace,
        WorkspaceProfileFormViewModel? profile,
        CancellationToken cancellationToken)
    {
        var roles = JournalRoles.GetAssignedRoles(user);
        var form = profile ?? new WorkspaceProfileFormViewModel
        {
            FirstName = user.FirstName,
            LastName = user.LastName,
            Affiliation = user.Affiliation,
            Designation = user.Designation,
            Country = user.Country,
            ResearchInterests = user.ResearchInterests,
            ProfileImageUrl = user.ProfileImage?.SecureUrl ?? user.ProfileImageUrl,
            PhoneNumber = user.PhoneNumber,
            WebsiteUrl = user.WebsiteUrl,
            LinkedInUrl = user.LinkedInUrl,
            Biography = user.Biography,
            OrcidId = user.OrcidId,
            PreferredLanguage = user.PreferredLanguage,
            TimeZone = user.TimeZone
        };
        var model = new WorkspaceProfileViewModel
        {
            Workspace = workspace,
            WorkspaceLabel = WorkspaceLabel(workspace),
            Email = user.Email,
            Roles = string.Join(", ", roles),
            Profile = form,
            CurrentProfileImage = user.ProfileImage,
            ContributionsUrl = WorkspaceContributionsUrl(workspace),
            ActivityUrl = WorkspaceActivityUrl(workspace),
            CompletenessPercent = CalculateProfileCompleteness(user, form)
        };

        try
        {
            if (workspace == JournalRoles.Author)
            {
                var records = await _manuscripts.GetForAuthorAsync(
                    user.Id,
                    new ManuscriptSubmissionQuery { Page = 1, PageSize = 50 },
                    cancellationToken);
                model.RecentContributions = records.Items
                    .OrderByDescending(item => item.SubmittedAtUtc)
                    .Take(3)
                    .Select(item => new WorkspaceProfileItemViewModel
                    {
                        Title = item.Title,
                        Detail = $"{item.ReferenceNumber} · {item.Status}",
                        OccurredAtUtc = item.LastUpdatedAtUtc
                    })
                    .ToArray();
                model.RecentActivity = records.Items
                    .OrderByDescending(item => item.LastUpdatedAtUtc)
                    .Take(3)
                    .Select(item => new WorkspaceProfileItemViewModel
                    {
                        Title = "Submission updated",
                        Detail = $"{item.Title} · {item.Status}",
                        OccurredAtUtc = item.LastUpdatedAtUtc
                    })
                    .ToArray();
            }
            else if (workspace == JournalRoles.Editor)
            {
                var records = await _manuscripts.GetRecentForEditorialAsync(100, cancellationToken);
                var activity = records
                    .SelectMany(submission => submission.WorkflowHistory
                        .Where(item => string.Equals(item.ActorUserId, user.Id, StringComparison.Ordinal))
                        .Select(item => new
                        {
                            SubmissionId = submission.Id,
                            SubmissionTitle = submission.Title,
                            item.Action,
                            item.CreatedAtUtc
                        }))
                    .OrderByDescending(item => item.CreatedAtUtc)
                    .ToArray();
                model.RecentContributions = activity
                    .GroupBy(item => item.SubmissionId)
                    .Select(group => group.First())
                    .OrderByDescending(item => item.CreatedAtUtc)
                    .Take(3)
                    .Select(item => new WorkspaceProfileItemViewModel
                    {
                        Title = item.SubmissionTitle,
                        Detail = $"Editorial work · {item.Action}",
                        OccurredAtUtc = item.CreatedAtUtc
                    })
                    .ToArray();
                model.RecentActivity = activity
                    .Take(3)
                    .Select(item => new WorkspaceProfileItemViewModel
                    {
                        Title = item.Action,
                        Detail = item.SubmissionTitle,
                        OccurredAtUtc = item.CreatedAtUtc
                    })
                    .ToArray();
            }
            else if (workspace == JournalRoles.Reviewer)
            {
                var assignments = await _manuscripts.GetForReviewerAsync(
                    user.Id,
                    new ReviewerAssignmentQuery { Page = 1, PageSize = 100 },
                    cancellationToken);
                model.RecentContributions = assignments.Items
                    .Where(item => item.ReviewSubmittedAtUtc.HasValue)
                    .OrderByDescending(item => item.ReviewSubmittedAtUtc)
                    .Take(3)
                    .Select(item => new WorkspaceProfileItemViewModel
                    {
                        Title = item.Title,
                        Detail = $"Review completed · {item.ReferenceNumber}",
                        OccurredAtUtc = item.ReviewSubmittedAtUtc!.Value
                    })
                    .ToArray();
                model.RecentActivity = assignments.Items
                    .OrderByDescending(item => item.ReviewSubmittedAtUtc ?? item.AssignedAtUtc)
                    .Take(3)
                    .Select(item => new WorkspaceProfileItemViewModel
                    {
                        Title = "Review assignment",
                        Detail = $"{item.Title} · {item.AssignmentStatus}",
                        OccurredAtUtc = item.ReviewSubmittedAtUtc ?? item.AssignedAtUtc
                    })
                    .ToArray();
            }
            else
            {
                model.ActivityNotice =
                    "Administrative activity is not yet connected to an audit-event source. No sample events are shown.";
            }
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError(
                "Workspace profile activity load failed for {Workspace} ({ExceptionType}).",
                workspace,
                exception.GetType().Name);
            model.ActivityNotice =
                "Workspace activity could not be loaded right now. Your profile details remain available.";
        }

        return model;
    }

    private void SetProfilePage(string workspace)
    {
        ViewData["IsLiveProfile"] = true;
        ViewData["MaximumProfileImageBytes"] =
            _configuration.GetValue<long?>("Cloudinary:MaximumImageSizeBytes") ?? 5 * 1024 * 1024;
        ViewData["Title"] = workspace == JournalRoles.Editor ? "My Editorial Profile" : "My Profile";
        ViewData["Description"] = "Manage your journal account profile and review your recent workspace activity.";
        ViewData["ProfileWorkspace"] = workspace;
        switch (workspace)
        {
            case JournalRoles.Author:
                ViewData["ActiveDashboardItem"] = "My Profile";
                break;
            case JournalRoles.Editor:
                ViewData["ActiveEditorItem"] = "My Editorial Profile";
                break;
            case JournalRoles.Reviewer:
                ViewData["ActiveReviewerItem"] = "Profile";
                break;
            case JournalRoles.Administrator:
                ViewData["AdminPageId"] = "admin-profile";
                break;
        }
    }

    private static string? ResolveWorkspace(string? workspace, AuthUser user)
    {
        var roles = JournalRoles.GetAssignedRoles(user);
        var selectedRole = workspace?.Trim().ToLowerInvariant() switch
        {
            "admin" or "administrator" => JournalRoles.Administrator,
            "editor" => JournalRoles.Editor,
            "reviewer" => JournalRoles.Reviewer,
            "author" => JournalRoles.Author,
            _ => null
        };

        if (!string.IsNullOrWhiteSpace(workspace) && selectedRole is null)
        {
            return null;
        }

        selectedRole ??= new[]
        {
            JournalRoles.Administrator,
            JournalRoles.Editor,
            JournalRoles.Reviewer,
            JournalRoles.Author
        }.FirstOrDefault(role => roles.Contains(role, StringComparer.OrdinalIgnoreCase));

        return selectedRole is not null && roles.Contains(selectedRole, StringComparer.OrdinalIgnoreCase)
            ? selectedRole
            : null;
    }

    private static string WorkspaceLabel(string workspace) => workspace switch
    {
        JournalRoles.Administrator => "Administration Workspace",
        JournalRoles.Editor => "Editorial Workspace",
        JournalRoles.Reviewer => "Reviewer Workspace",
        _ => "Author Workspace"
    };

    private static string WorkspaceContributionsUrl(string workspace) => workspace switch
    {
        JournalRoles.Administrator => "/Admin/Dashboard/Activity",
        JournalRoles.Editor => "/Editor/Dashboard/Manuscripts",
        JournalRoles.Reviewer => "/Reviewer/Dashboard/Assignments",
        _ => "/Author/Dashboard/Manuscripts"
    };

    private static string WorkspaceActivityUrl(string workspace) => workspace switch
    {
        JournalRoles.Administrator => "/Admin/Dashboard/Activity",
        JournalRoles.Editor => "/Editor/Dashboard/Manuscripts",
        JournalRoles.Reviewer => "/Reviewer/Dashboard/Assignments",
        _ => "/Author/Dashboard/Manuscripts"
    };

    private static int CalculateProfileCompleteness(AuthUser user, WorkspaceProfileFormViewModel profile)
    {
        var completed = new[]
        {
            profile.FirstName,
            profile.LastName,
            user.Email,
            profile.Designation,
            profile.Affiliation,
            profile.Country,
            profile.ResearchInterests,
            profile.Biography,
            profile.OrcidId,
            profile.ProfileImageUrl
        }.Count(value => !string.IsNullOrWhiteSpace(value));
        return completed * 10;
    }

    private static async Task<string?> DetectProfileImageMediaTypeAsync(
        Stream image,
        CancellationToken cancellationToken)
    {
        var header = new byte[12];
        var bytesRead = 0;
        while (bytesRead < header.Length)
        {
            var read = await image.ReadAsync(header.AsMemory(bytesRead), cancellationToken);
            if (read == 0)
            {
                break;
            }

            bytesRead += read;
        }

        if (bytesRead >= 3 &&
            header[0] == 0xff &&
            header[1] == 0xd8 &&
            header[2] == 0xff)
        {
            return "image/jpeg";
        }

        if (bytesRead >= 8 &&
            header.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a }))
        {
            return "image/png";
        }

        if (bytesRead >= 12 &&
            header.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
            header.AsSpan(8, 4).SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }

        return null;
    }

    private IActionResult ProfileValidationFailure(
        WorkspaceProfileViewModel model,
        bool isAjaxRequest,
        int statusCode)
    {
        if (!isAjaxRequest)
        {
            return View("Profile", model);
        }

        Response.StatusCode = statusCode;
        var errors = ModelState.Values
            .SelectMany(value => value.Errors)
            .Select(error => error.ErrorMessage)
            .Where(message => !string.IsNullOrWhiteSpace(message))
            .ToArray();
        return Json(new
        {
            success = false,
            message = errors.FirstOrDefault() ?? "Review the profile details and try again.",
            errors
        });
    }

    private bool IsAjaxRequest() =>
        string.Equals(
            Request.Headers["X-Requested-With"],
            "XMLHttpRequest",
            StringComparison.OrdinalIgnoreCase);

    private string BuildProfileImageFolder(string workspace)
    {
        var subfolder = workspace switch
        {
            JournalRoles.Administrator => "admin",
            JournalRoles.Editor => "editors",
            JournalRoles.Reviewer => "reviewers",
            JournalRoles.Author => "authors",
            _ => "users"
        };
        var root = (_configuration["Cloudinary:ProfileImageFolder"] ?? "journal/profile-images").Trim('/');
        return $"{root}/{subfolder}";
    }

    private async Task CleanupImageIfUnreferencedAsync(ImageAsset image)
    {
        try
        {
            if (await _authenticationService.IsProfileImageReferencedAsync(
                    image.PublicId,
                    CancellationToken.None))
            {
                return;
            }
        }
        catch (AuthenticationStoreException exception)
        {
            _logger.LogError(
                exception,
                "Could not verify Cloudinary profile image references; preserving asset {PublicId}.",
                image.PublicId);
            return;
        }

        await CleanupImageOrEnqueueAsync(image);
    }

    private async Task CleanupImageOrEnqueueAsync(ImageAsset image)
    {
        try
        {
            await _profileImageUploader.DeleteAsync(image.PublicId, CancellationToken.None);
        }
        catch (ProfileImageUploadException exception)
        {
            _logger.LogWarning(
                exception,
                "Cloudinary image cleanup failed for {PublicId}; queuing a retry.",
                image.PublicId);
            try
            {
                await _imageCleanupRepository.EnqueueAsync(image.PublicId, CancellationToken.None);
            }
            catch (MongoException queueException)
            {
                _logger.LogCritical(
                    queueException,
                    "Cloudinary cleanup retry could not be persisted for {PublicId}.",
                    image.PublicId);
            }
            catch (TimeoutException queueException)
            {
                _logger.LogCritical(
                    queueException,
                    "Cloudinary cleanup retry timed out for {PublicId}.",
                    image.PublicId);
            }
        }
    }

    private async Task SignInAsync(AuthenticatedSession session)
    {
        await HttpContext.SignInAsync(
            AuthSchemes.Cookie,
            CreatePrincipal(session.User, session.SessionToken),
            new AuthenticationProperties
            {
                IsPersistent = true,
                AllowRefresh = false,
                IssuedUtc = DateTimeOffset.UtcNow,
                ExpiresUtc = new DateTimeOffset(session.ExpiresAtUtc, TimeSpan.Zero)
            });
    }

    private IActionResult RenderStatus(AuthStatusPageModel model)
    {
        ViewData["Title"] = model.Title;
        ViewData["MetaDescription"] = model.Description;
        return View("Status", model);
    }

    private IActionResult JsonError(string code, string message, int statusCode)
    {
        Response.StatusCode = statusCode;
        return Json(new { success = false, code, message });
    }

    private IActionResult StoreUnavailable()
    {
        return StatusCode(StatusCodes.Status503ServiceUnavailable, new
        {
            success = false,
            message = "The account service is temporarily unavailable. Try again later."
        });
    }

    private void SetGoogleAvailability()
    {
        ViewData["GoogleLoginEnabled"] =
            !string.IsNullOrWhiteSpace(_configuration["Authentication:Google:ClientId"]) &&
            !string.IsNullOrWhiteSpace(_configuration["Authentication:Google:ClientSecret"]);
    }

    private bool IsEmailDeliveryConfigured() =>
        !string.IsNullOrWhiteSpace(_configuration["Smtp:Host"]) &&
        int.TryParse(_configuration["Smtp:Port"], out var port) &&
        port is >= 1 and <= 65535 &&
        MailAddress.TryCreate(_configuration["Smtp:FromAddress"], out _);

    private string? GetPublicBaseUrl()
    {
        var configured = _configuration["APP_BASE_URL"];
        if (!string.IsNullOrWhiteSpace(configured) &&
            Uri.TryCreate(configured, UriKind.Absolute, out var baseUri))
        {
            return baseUri.AbsoluteUri.TrimEnd('/');
        }

        var serverUrls = _configuration["ASPNETCORE_URLS"];
        var firstUrl = serverUrls?
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault();
        return Uri.TryCreate(firstUrl, UriKind.Absolute, out var serverUri)
            ? serverUri.AbsoluteUri.TrimEnd('/')
            : null;
    }

    private string SafeRedirectUrl(string? returnUrl, AuthUser user)
    {
        if (Url.IsLocalUrl(returnUrl))
        {
            return returnUrl!;
        }

        return JournalRoles.GetLandingRole(user) switch
        {
            JournalRoles.Administrator => "/Admin/Dashboard/Index",
            JournalRoles.Editor => "/Editor/Dashboard/Index",
            JournalRoles.Reviewer => "/Reviewer/Dashboard/Index",
            JournalRoles.Author => "/Author/Dashboard/Index",
            _ => "/"
        };
    }

    private static ClaimsPrincipal CreatePrincipal(AuthUser user, string sessionToken)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Name, $"{user.FirstName} {user.LastName}".Trim()),
            new(ClaimTypes.Email, user.Email),
            new("given_name", user.FirstName),
            new("family_name", user.LastName),
            new(AuthClaims.SessionId, sessionToken),
            new(AuthClaims.SecurityVersion, user.SecurityVersion.ToString(
                System.Globalization.CultureInfo.InvariantCulture))
        };
        claims.AddRange(JournalRoles.GetAssignedRoles(user).Select(role => new Claim(ClaimTypes.Role, role)));
        var profileImageUrl = user.ProfileImage?.SecureUrl ?? user.ProfileImageUrl;
        if (!string.IsNullOrWhiteSpace(profileImageUrl))
        {
            claims.Add(new Claim(AuthClaims.ProfileImageUrl, profileImageUrl));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, AuthSchemes.Cookie));
    }

    private static string GoogleState(AuthResultCode resultCode) => resultCode switch
    {
        AuthResultCode.EmailNotVerified => "google-unverified",
        AuthResultCode.AccountUnavailable => "google-unavailable",
        AuthResultCode.ProviderConflict => "google-conflict",
        AuthResultCode.ProviderEmailUnverified => "google-unverified",
        _ => "google-failed"
    };

    private (string Code, string Message) GetLoginError(AuthResultCode resultCode) => resultCode switch
    {
        AuthResultCode.InvalidCredentials => ("credentials", "The email address or password is incorrect."),
        AuthResultCode.EmailNotVerified => ("not-verified", "Verify your email address before signing in."),
        AuthResultCode.AccountLocked => ("locked", "Too many unsuccessful attempts. Wait before trying again."),
        AuthResultCode.AccountUnavailable => ("unavailable", "This account is currently unavailable."),
        AuthResultCode.GoogleOnlyAccount => ("google-only", "This account uses Google sign-in. Continue with Google."),
        _ => ("unavailable", "Sign-in is temporarily unavailable. Try again later.")
    };

    private void LogStoreFailure(string operation, AuthenticationStoreException exception)
    {
        _logger.LogError(
            "Authentication data store unavailable during {Operation} ({ExceptionType}).",
            operation,
            exception.InnerException?.GetType().Name ?? exception.GetType().Name);
    }
}
