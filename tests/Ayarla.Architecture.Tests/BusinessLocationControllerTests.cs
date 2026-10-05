using System.Text.Json;
using Ayarla.Application.DTOs.BusinessLocation;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Models.BusinessLocation;
using Ayarla.WebAPI.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ayarla.Architecture.Tests;

public sealed class BusinessLocationControllerTests
{
    [Theory]
    [InlineData("verify", "http")]
    [InlineData("verify", "cancelled")]
    [InlineData("verify", "json")]
    [InlineData("provinces", "http")]
    [InlineData("provinces", "cancelled")]
    [InlineData("provinces", "json")]
    [InlineData("districts", "http")]
    [InlineData("districts", "cancelled")]
    [InlineData("districts", "json")]
    [InlineData("neighborhoods", "http")]
    [InlineData("neighborhoods", "cancelled")]
    [InlineData("neighborhoods", "json")]
    public async Task Provider_failure_returns_safe_retryable_dependency_error(
        string endpoint,
        string failure)
    {
        Exception providerException = failure switch
        {
            "http" => new HttpRequestException("sensitive provider details"),
            "cancelled" => new OperationCanceledException("sensitive provider details"),
            "json" => new JsonException("sensitive provider details"),
            _ => throw new NotSupportedException()
        };
        var catalog = new StubCatalog(_ => Task.FromException<IReadOnlyList<AddressOptionDto>>(
            providerException));
        var verification = new StubVerification(_ =>
            Task.FromException<BusinessLocationVerificationDto>(providerException));
        var controller = CreateController(catalog, verification);

        var exception = await Assert.ThrowsAsync<ExternalDependencyException>(() =>
            Invoke(controller, endpoint, CancellationToken.None));

        Assert.Same(providerException, exception.InnerException);
        Assert.Contains("Lütfen tekrar dene", exception.Message);
        Assert.DoesNotContain("sensitive", exception.Message);
    }

    [Theory]
    [InlineData("verify")]
    [InlineData("provinces")]
    [InlineData("districts")]
    [InlineData("neighborhoods")]
    public async Task Complete_provider_operation_is_bounded_even_when_provider_ignores_cancellation(
        string endpoint)
    {
        var timeProvider = new ManualDeadlineTimeProvider();
        var catalogCompletion = new TaskCompletionSource<IReadOnlyList<AddressOptionDto>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var verificationCompletion = new TaskCompletionSource<BusinessLocationVerificationDto>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var catalog = new StubCatalog(_ => catalogCompletion.Task);
        var verification = new StubVerification(_ => verificationCompletion.Task);
        var controller = CreateController(catalog, verification, timeProvider);

        var result = Invoke(controller, endpoint, CancellationToken.None);
        Assert.False(result.IsCompleted);
        Assert.Equal(TimeSpan.FromSeconds(12), timeProvider.DueTime);
        timeProvider.TriggerDeadline();

        await Assert.ThrowsAsync<ExternalDependencyException>(() => result);
        Assert.True(endpoint == "verify"
            ? verification.ReceivedToken.IsCancellationRequested
            : catalog.ReceivedToken.IsCancellationRequested);
        Assert.False(endpoint == "verify"
            ? verificationCompletion.Task.IsCompleted
            : catalogCompletion.Task.IsCompleted);
        Assert.True(timeProvider.TimerDisposed);
    }

    [Theory]
    [InlineData("verify")]
    [InlineData("provinces")]
    [InlineData("districts")]
    [InlineData("neighborhoods")]
    public async Task Caller_cancellation_is_not_misreported_as_provider_unavailability(string endpoint)
    {
        using var source = new CancellationTokenSource();
        var catalog = new StubCatalog(async token =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Array.Empty<AddressOptionDto>();
        });
        var verification = new StubVerification(async token =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new BusinessLocationVerificationDto();
        });
        var controller = CreateController(catalog, verification);

        var result = Invoke(controller, endpoint, source.Token);
        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => result);
        Assert.True(endpoint == "verify"
            ? verification.ReceivedToken.IsCancellationRequested
            : catalog.ReceivedToken.IsCancellationRequested);
    }

    [Fact]
    public async Task Address_or_device_validation_failure_is_preserved()
    {
        var validationException = new RequestValidationException("Geçerli konum gereklidir.");
        var controller = CreateController(
            new StubCatalog(_ => Task.FromResult<IReadOnlyList<AddressOptionDto>>([])),
            new StubVerification(_ =>
                Task.FromException<BusinessLocationVerificationDto>(validationException)));

        var exception = await Assert.ThrowsAsync<RequestValidationException>(() =>
            controller.VerifyBusiness(new VerifyBusinessLocationDto(), CancellationToken.None));

        Assert.Same(validationException, exception);
    }

    [Theory]
    [InlineData("verify")]
    [InlineData("provinces")]
    [InlineData("districts")]
    [InlineData("neighborhoods")]
    public async Task Successful_provider_response_disposes_deadline(string endpoint)
    {
        var timeProvider = new ManualDeadlineTimeProvider();
        IReadOnlyList<AddressOptionDto> options = [new() { Id = 34, Name = "İstanbul" }];
        var verified = new BusinessLocationVerificationDto { VerificationToken = "test-only-token" };
        var controller = CreateController(
            new StubCatalog(_ => Task.FromResult(options)),
            new StubVerification(_ => Task.FromResult(verified)),
            timeProvider);

        var result = Assert.IsType<OkObjectResult>(
            await Invoke(controller, endpoint, CancellationToken.None));

        Assert.Same(endpoint == "verify" ? (object)verified : options, result.Value);
        Assert.True(timeProvider.TimerDisposed);
    }

    private static LocationController CreateController(
        StubCatalog catalog,
        StubVerification verification,
        TimeProvider? timeProvider = null) =>
        new(catalog, verification, NullLogger<LocationController>.Instance, timeProvider);

    private static Task<IActionResult> Invoke(
        LocationController controller,
        string endpoint,
        CancellationToken token) => endpoint switch
        {
            "verify" => controller.VerifyBusiness(new VerifyBusinessLocationDto(), token),
            "provinces" => controller.GetProvinces(token),
            "districts" => controller.GetDistricts(34, token),
            "neighborhoods" => controller.GetNeighborhoods(1103, token),
            _ => throw new NotSupportedException()
        };

    private sealed class StubCatalog(
        Func<CancellationToken, Task<IReadOnlyList<AddressOptionDto>>> operation)
        : IBusinessAddressCatalog
    {
        public CancellationToken ReceivedToken { get; private set; }

        public Task<IReadOnlyList<AddressOptionDto>> GetProvincesAsync(
            CancellationToken cancellationToken = default) => Execute(cancellationToken);

        public Task<IReadOnlyList<AddressOptionDto>> GetDistrictsAsync(
            int provinceId,
            CancellationToken cancellationToken = default) => Execute(cancellationToken);

        public Task<IReadOnlyList<AddressOptionDto>> GetNeighborhoodsAsync(
            int districtId,
            CancellationToken cancellationToken = default) => Execute(cancellationToken);

        public Task<CanonicalBusinessAddress> ResolveAsync(
            int provinceId,
            int districtId,
            int neighborhoodId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        private Task<IReadOnlyList<AddressOptionDto>> Execute(CancellationToken token)
        {
            ReceivedToken = token;
            return operation(token);
        }
    }

    private sealed class StubVerification(
        Func<CancellationToken, Task<BusinessLocationVerificationDto>> operation)
        : IBusinessLocationVerificationService
    {
        public CancellationToken ReceivedToken { get; private set; }

        public Task<BusinessLocationVerificationDto> VerifyAsync(
            VerifyBusinessLocationDto request,
            CancellationToken cancellationToken = default)
        {
            ReceivedToken = cancellationToken;
            return operation(cancellationToken);
        }

        public VerifiedBusinessLocation ReadVerifiedLocation(
            string verificationToken,
            int provinceId,
            int districtId,
            int neighborhoodId,
            string street,
            string addressDetail) => throw new NotSupportedException();
    }

    private sealed class ManualDeadlineTimeProvider : TimeProvider
    {
        private ManualTimer? _timer;
        public TimeSpan DueTime { get; private set; }
        public bool TimerDisposed => _timer?.Disposed == true;

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period)
        {
            DueTime = dueTime;
            return _timer = new ManualTimer(callback, state);
        }

        public void TriggerDeadline() => _timer!.Trigger();

        private sealed class ManualTimer(TimerCallback callback, object? state) : ITimer
        {
            public bool Disposed { get; private set; }

            public void Trigger()
            {
                if (!Disposed)
                {
                    callback(state);
                }
            }

            public bool Change(TimeSpan dueTime, TimeSpan period) => !Disposed;
            public void Dispose() => Disposed = true;
            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
