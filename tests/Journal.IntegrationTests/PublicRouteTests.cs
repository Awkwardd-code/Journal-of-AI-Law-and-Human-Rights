using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace Journal.IntegrationTests;

public sealed class PublicRouteTests
{
    [Fact]
    public void JournalPagesControllerDeclaresNavigationRoutes()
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
            "/archive", "/current-issue", "/guidelines", "/call-for-papers", "/about"
        })
        {
            Assert.Contains(requiredRoute, routes);
        }
    }
}
