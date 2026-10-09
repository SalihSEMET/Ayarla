using System.Reflection;
using Ayarla.WebAPI.Controllers;
using Ayarla.WebAPI.Middleware;
using Ayarla.WebAPI.Versioning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace Ayarla.Architecture.Tests;

public sealed class ApiV1CompatibilitySpecifications
{
    [Theory]
    [InlineData("api/[controller]", "api/v1/[controller]")]
    [InlineData("api/trust-center", "api/v1/trust-center")]
    public void V1AliasRetainsLegacySelectorAndCopiesMetadata(string template, string expected)
    {
        var controller = new ControllerModel(typeof(ChatController).GetTypeInfo(), []);
        var selector = new SelectorModel { AttributeRouteModel = new AttributeRouteModel(new RouteAttribute(template)) };
        selector.EndpointMetadata.Add("permission-marker");
        controller.Selectors.Add(selector);
        new ApiV1RouteConvention().Apply(controller);
        Assert.Equal(2, controller.Selectors.Count);
        Assert.Equal(template, controller.Selectors[0].AttributeRouteModel!.Template);
        Assert.Equal(expected, controller.Selectors[1].AttributeRouteModel!.Template);
        Assert.Contains("permission-marker", controller.Selectors[1].EndpointMetadata);
        new ApiV1RouteConvention().Apply(controller);
        Assert.Equal(2, controller.Selectors.Count);
    }

    [Theory]
    [InlineData("api/v1/chat")]
    [InlineData("api/v2/chat")]
    [InlineData("api/v{version}/chat")]
    public void ExplicitVersionRoutesNeverAcquireNestedV1Aliases(string template)
    {
        var controller = new ControllerModel(typeof(ChatController).GetTypeInfo(), []);
        controller.Selectors.Add(new SelectorModel { AttributeRouteModel = new(new RouteAttribute(template)) });
        new ApiV1RouteConvention().Apply(controller);
        Assert.Single(controller.Selectors);
    }

    [Theory]
    [InlineData("/api/chat", ApiPathKind.Legacy)]
    [InlineData("/api/v1/chat", ApiPathKind.V1)]
    [InlineData("/API/V1/chat", ApiPathKind.V1)]
    [InlineData("/api/v2/chat", ApiPathKind.UnsupportedVersion)]
    [InlineData("/api/v1evil/chat", ApiPathKind.UnsupportedVersion)]
    [InlineData("/apiary/chat", ApiPathKind.NonApi)]
    [InlineData("/hubs/chat", ApiPathKind.NonApi)]
    public void UnknownVersionsDoNotClaimTheV1OrLegacyContract(string path, ApiPathKind expected)
        => Assert.Equal(expected, ApiVersionPath.Classify(path));

    [Theory]
    [InlineData("/api/trust-center/reports", "GET", true)]
    [InlineData("/api/v1/trust-center/reports/page", "GET", true)]
    [InlineData("/api/v1/trust-center/reports/a/appeal", "POST", true)]
    [InlineData("/api/v1/account-security/sessions", "DELETE", true)]
    [InlineData("/api/v1/auth/refresh", "POST", true)]
    [InlineData("/api/v1/trust-center/reports", "POST", false)]
    [InlineData("/api/v1/dashboard/appointments/page", "GET", false)]
    [InlineData("/api/v1evil/account-security", "GET", false)]
    public void RecoveryAccessIsEquivalentAndOperationalAccessRemainsDenied(string path, string method, bool allowed)
        => Assert.Equal(allowed, TrustSuspensionMiddleware.AllowsSuspendedAccess(path, method));
}
