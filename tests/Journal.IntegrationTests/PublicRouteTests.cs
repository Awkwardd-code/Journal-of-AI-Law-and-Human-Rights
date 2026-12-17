using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace Journal.IntegrationTests;

public sealed class PublicRouteTests
{
    [Fact]
    public void JournalPagesControllerDeclaresPublicPageRoutes()
    {
        var controllerType = typeof(Journal.Web.Controllers.JournalPagesController);
        var routes = controllerType
            .GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .SelectMany(method => method.GetCustomAttributes<HttpMethodAttribute>())
            .SelectMany(attribute => attribute.Template is null ? [] : new[] { attribute.Template })
            .Concat(controllerType
                .GetMethods(BindingFlags.Instance | BindingFlags.Public)
                .SelectMany(method => method.GetCustomAttributes<RouteAttribute>())
                .Select(route => route.Template))
            .Where(route => route is not null)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var requiredRoute in new[]
        {
            "/archives", "/archives/{slug}", "/archive", "/archive/{slug}", "/articles", "/articles/{slug}", "/current-issue",
            "/guidelines", "/call-for-papers", "/authors", "/authors/directory", "/authors/{id}",
            "/editorial-board", "/announcements", "/faq", "/indexing", "/sitemap", "/submissions",
            "/reviewers/apply", "/terms", "/privacy", "/ethics", "/peer-review", "/open-access",
            "/copyright", "/plagiarism", "/research-ethics", "/ai-use", "/corrections",
            "/disclaimer", "/accessibility", "/about", "/contact", "/reviewers/apply"
        })
        {
            Assert.Contains(requiredRoute, routes);
        }
    }

    [Fact]
    public void IdentityAccountControllerExposesExpectedGetAndPostActions()
    {
        var controllerType = typeof(Journal.Web.Areas.Identity.Controllers.AccountController);
        var actions = controllerType.GetMethods(BindingFlags.Instance | BindingFlags.Public);
        var requiredGetActions = new[]
        {
            "Login", "Register", "ForgotPassword", "ResetPassword", "AccessDenied",
            "EmailVerification", "VerificationCode", "TwoFactor", "AccountActivation",
            "AccountLocked", "SessionExpired", "SignedOut", "RegistrationComplete",
            "PasswordResetComplete", "EditorAccess", "AuthenticationError", "ExternalLoginCallback",
            "Manage", "ActiveSessions"
        };

        foreach (var actionName in requiredGetActions)
        {
            Assert.Contains(actions, action =>
                action.Name == actionName &&
                action.GetCustomAttributes().Any(attribute => attribute is HttpGetAttribute));
        }

        foreach (var actionName in new[]
                 {
                     "Login", "Register", "ForgotPassword", "ResetPassword", "VerifyEmail",
                     "ResendVerificationCode", "ExternalLogin", "Logout", "RevokeSession",
                     "RevokeAllSessions", "UpdateProfile"
                 })
        {
            Assert.Contains(actions, action =>
                action.Name == actionName &&
                action.GetCustomAttributes().Any(attribute => attribute is HttpPostAttribute));
        }
    }

    [Fact]
    public void ContactFormRequiresConsentBeforeSavingPersonalInformation()
    {
        var model = new Journal.Web.Controllers.ContactFormModel
        {
            Name = "Alex Reader",
            Email = "alex@example.com",
            InquiryType = "general",
            Subject = "A question",
            Message = "I have a question for the journal team.",
            ConsentAccepted = false
        };
        var validationResults = new List<System.ComponentModel.DataAnnotations.ValidationResult>();

        var isValid = System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
            model,
            new System.ComponentModel.DataAnnotations.ValidationContext(model),
            validationResults,
            validateAllProperties: true);

        Assert.False(isValid);
        Assert.Contains(validationResults, result =>
            result.MemberNames.Contains(nameof(model.ConsentAccepted)));
    }
}
