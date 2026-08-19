using System.Reflection;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Common;
using Ayarla.Infrastructure.Authentication;
using Ayarla.WebAPI.Controllers;

namespace Ayarla.Architecture.Tests;

public class LayerDependencyTests
{
    [Fact]
    public void Domain_does_not_reference_other_ayarla_projects()
    {
        var references = GetAyarlaReferences(typeof(BaseEntity).Assembly);

        Assert.Empty(references);
    }

    [Fact]
    public void Application_only_references_domain()
    {
        var references = GetAyarlaReferences(typeof(IAuthService).Assembly);

        Assert.DoesNotContain("Ayarla.Infrastructure", references);
        Assert.DoesNotContain("Ayarla.WebAPI", references);
    }

    [Fact]
    public void Infrastructure_does_not_reference_web_api()
    {
        var references = GetAyarlaReferences(typeof(JwtProvider).Assembly);

        Assert.DoesNotContain("Ayarla.WebAPI", references);
    }

    [Fact]
    public void Web_api_is_the_composition_root()
    {
        var references = GetAyarlaReferences(typeof(AuthController).Assembly);

        Assert.Contains("Ayarla.Application", references);
        Assert.Contains("Ayarla.Infrastructure", references);
    }

    private static string[] GetAyarlaReferences(Assembly assembly)
    {
        return assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .Where(name => name is not null && name.StartsWith("Ayarla.", StringComparison.Ordinal))
            .Cast<string>()
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
    }
}
