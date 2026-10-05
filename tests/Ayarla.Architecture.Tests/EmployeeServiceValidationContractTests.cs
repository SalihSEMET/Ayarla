using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using Ayarla.Application.DTOs.EmployeeService;
using Ayarla.WebAPI.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Ayarla.Architecture.Tests;

public sealed class EmployeeServiceValidationContractTests
{
    private static readonly Type[] RequestTypes =
    [typeof(CreateEmployeeServiceDto), typeof(ApproveEmployeeServiceDto)];

    public static TheoryData<Type> ServiceRequestTypes => new()
    {
        typeof(CreateEmployeeServiceDto),
        typeof(ApproveEmployeeServiceDto)
    };

    public static IEnumerable<object[]> PriceCases()
    {
        foreach (var culture in new[] { "tr-TR", "de-DE", "en-US" })
        foreach (var requestType in RequestTypes)
        foreach (var (price, isValid) in new[]
                 {
                     (0m, true),
                     (1000m, true),
                     (1000.25m, true),
                     (999999999.99m, true),
                     (-0.01m, false),
                     (1000000000m, false)
                 })
        {
            yield return [culture, requestType, price, isValid];
        }
    }

    public static IEnumerable<object[]> TimingCases()
    {
        foreach (var culture in new[] { "tr-TR", "de-DE", "en-US" })
        foreach (var requestType in RequestTypes)
        foreach (var (duration, buffer, invalidField) in new[]
                 {
                     (5, 0, (string?)null),
                     (1440, 240, null),
                     (4, 15, nameof(CreateEmployeeServiceDto.DurationInMinutes)),
                     (1441, 15, nameof(CreateEmployeeServiceDto.DurationInMinutes)),
                     (30, -1, nameof(CreateEmployeeServiceDto.BufferInMinutes)),
                     (30, 241, nameof(CreateEmployeeServiceDto.BufferInMinutes))
                 })
        {
            yield return [culture, requestType, duration, buffer, invalidField!];
        }
    }

    [Theory]
    [MemberData(nameof(ServiceRequestTypes))]
    public void Price_range_explicitly_uses_invariant_culture(Type requestType)
    {
        var range = GetFreshPriceRange(requestType);

        Assert.Equal(typeof(decimal), range.OperandType);
        Assert.True(range.ParseLimitsInInvariantCulture);
        Assert.True(range.ConvertValueInInvariantCulture);
    }

    [Theory]
    [MemberData(nameof(PriceCases))]
    public void Fresh_price_attribute_preserves_decimal_limits_in_each_culture(
        string culture,
        Type requestType,
        decimal price,
        bool isValid)
    {
        using var cultureScope = new CultureScope(culture);
        // A fresh attribute avoids cached MVC/Validator metadata hiding a
        // culture-dependent first-request failure after an en-US validation.
        var range = GetFreshPriceRange(requestType);

        Assert.Equal(isValid, range.IsValid(price));
        Assert.Equal(0m, Assert.IsType<decimal>(range.Minimum));
        Assert.Equal(999999999.99m, Assert.IsType<decimal>(range.Maximum));
    }

    [Theory]
    [MemberData(nameof(PriceCases))]
    public void Mvc_validates_service_prices_without_culture_conversion_exceptions(
        string culture,
        Type requestType,
        decimal price,
        bool isValid)
    {
        using var cultureScope = new CultureScope(culture);
        using var context = ValidateWithMvc(CreateRequest(requestType, 30, 15, price));

        Assert.Equal(isValid, context.ActionContext.ModelState.IsValid);
        if (!isValid)
        {
            AssertFieldValidationProblem(context, nameof(CreateEmployeeServiceDto.Price));
        }
    }

    [Theory]
    [MemberData(nameof(TimingCases))]
    public void Mvc_preserves_service_timing_bounds_in_each_culture(
        string culture,
        Type requestType,
        int duration,
        int buffer,
        string? invalidField)
    {
        using var cultureScope = new CultureScope(culture);
        using var context = ValidateWithMvc(CreateRequest(requestType, duration, buffer, 1000m));

        Assert.Equal(invalidField is null, context.ActionContext.ModelState.IsValid);
        if (invalidField is not null)
        {
            AssertFieldValidationProblem(context, invalidField);
        }
    }

    private static RangeAttribute GetFreshPriceRange(Type requestType) =>
        requestType.GetProperty(nameof(CreateEmployeeServiceDto.Price))!
            .GetCustomAttribute<RangeAttribute>()!;

    private static object CreateRequest(
        Type requestType,
        int duration,
        int buffer,
        decimal price) => requestType == typeof(CreateEmployeeServiceDto)
        ? new CreateEmployeeServiceDto
        {
            EmployeeId = Guid.CreateVersion7(),
            ServiceName = "Example service",
            DurationInMinutes = duration,
            BufferInMinutes = buffer,
            Price = price
        }
        : new ApproveEmployeeServiceDto
        {
            DurationInMinutes = duration,
            BufferInMinutes = buffer,
            Price = price
        };

    private static MvcValidationContext ValidateWithMvc(object request)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddControllers();
        services.AddAyarlaProblemDetails();
        var provider = services.BuildServiceProvider();
        var actionContext = new ActionContext(
            new DefaultHttpContext { RequestServices = provider },
            new RouteData(),
            new ActionDescriptor(),
            new ModelStateDictionary());
        provider.GetRequiredService<IObjectModelValidator>()
            .Validate(actionContext, validationState: null, prefix: string.Empty, request);
        var apiBehavior = provider.GetRequiredService<IOptions<ApiBehaviorOptions>>().Value;

        return new MvcValidationContext(actionContext, apiBehavior, provider);
    }

    private static void AssertFieldValidationProblem(
        MvcValidationContext context,
        string field)
    {
        Assert.NotEmpty(context.ActionContext.ModelState[field]!.Errors);
        var result = Assert.IsType<BadRequestObjectResult>(
            context.ApiBehavior.InvalidModelStateResponseFactory(context.ActionContext));
        var problem = Assert.IsType<ValidationProblemDetails>(result.Value);

        Assert.Equal(StatusCodes.Status400BadRequest, problem.Status);
        Assert.Equal(ApiErrorCodes.ValidationError, problem.Extensions["errorCode"]);
        Assert.Contains(field, problem.Errors.Keys);
    }

    private sealed record MvcValidationContext(
        ActionContext ActionContext,
        ApiBehaviorOptions ApiBehavior,
        ServiceProvider Services) : IDisposable
    {
        public void Dispose() => Services.Dispose();
    }

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _originalCulture = CultureInfo.CurrentCulture;
        private readonly CultureInfo _originalUiCulture = CultureInfo.CurrentUICulture;

        public CultureScope(string culture)
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = _originalCulture;
            CultureInfo.CurrentUICulture = _originalUiCulture;
        }
    }
}
