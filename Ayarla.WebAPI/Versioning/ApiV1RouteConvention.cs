using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace Ayarla.WebAPI.Versioning;

// v1 aliases share the same action, authorization and rate-limit metadata.
// A future incompatible v2 must have its own controllers/contracts.
public sealed class ApiV1RouteConvention : IControllerModelConvention
{
    public void Apply(ControllerModel controller)
    {
        foreach (var selector in controller.Selectors.ToArray())
        {
            var route = selector.AttributeRouteModel;
            if (route?.Template is not { } template || !template.StartsWith("api/", StringComparison.OrdinalIgnoreCase)) continue;
            controller.Selectors.Add(new SelectorModel(selector)
            {
                AttributeRouteModel = new AttributeRouteModel(route)
                { Template = "api/v1/" + template[4..], Name = null }
            });
        }
    }
}
