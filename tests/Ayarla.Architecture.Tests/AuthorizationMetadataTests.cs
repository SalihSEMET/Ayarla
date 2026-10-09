using Ayarla.Application.DTOs.Appointment;
using Ayarla.WebAPI.Authorization;
using Ayarla.WebAPI.Controllers;
using Ayarla.WebAPI.Hubs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Ayarla.Architecture.Tests;

public class AuthorizationMetadataTests
{
    [Fact]
    public void Favorite_search_requires_customer_access_and_never_caches_private_results()
    {
        var action = typeof(MarketplaceController).GetMethod(nameof(MarketplaceController.Favorites))!;
        AssertPolicy(action, AuthorizationPolicies.Customer);
        Assert.Empty(action.GetCustomAttributes(typeof(AllowAnonymousAttribute), true));
        var cache = Assert.Single(action.GetCustomAttributes(typeof(ResponseCacheAttribute), true).Cast<ResponseCacheAttribute>());
        Assert.True(cache.NoStore);
        Assert.Equal(ResponseCacheLocation.None, cache.Location);
        Assert.Single(action.GetCustomAttributes(typeof(EnableRateLimitingAttribute), true));
        Assert.Null(typeof(Ayarla.Application.DTOs.Discovery.BusinessSearchRequestDto).GetProperty("UserId"));
        Assert.Null(typeof(Ayarla.Application.DTOs.Discovery.BusinessSearchRequestDto).GetProperty("CustomerId"));
    }

    [Theory]
    [InlineData(typeof(EmployeeController))]
    [InlineData(typeof(EmployeeScheduleController))]
    [InlineData(typeof(BusinessProfileController))]
    [InlineData(typeof(DashboardController))]
    [InlineData(typeof(AnalyticsController))]
    public void Tenant_management_controllers_require_business_owner_policy(Type controllerType)
    {
        Assert.Contains(
            controllerType.GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>(),
            attribute => attribute.Policy == AuthorizationPolicies.BusinessOwner);
    }

    [Fact]
    public void Service_proposals_require_employee_and_management_writes_require_owner()
    {
        AssertPolicy(
            typeof(EmployeeServiceController).GetMethod(nameof(EmployeeServiceController.ProposeService))!,
            AuthorizationPolicies.Employee);
        AssertPolicy(
            typeof(EmployeeServiceController).GetMethod(nameof(EmployeeServiceController.AddService))!,
            AuthorizationPolicies.BusinessOwner);
        AssertPolicy(
            typeof(EmployeeServiceController).GetMethod(nameof(EmployeeServiceController.UpdateService))!,
            AuthorizationPolicies.BusinessOwner);
        AssertPolicy(
            typeof(EmployeeServiceController).GetMethod(nameof(EmployeeServiceController.ApproveService))!,
            AuthorizationPolicies.BusinessOwner);
        AssertPolicy(
            typeof(EmployeeServiceController).GetMethod(nameof(EmployeeServiceController.RejectService))!,
            AuthorizationPolicies.BusinessOwner);
    }

    [Fact]
    public void Attendance_qr_and_reports_require_owner_while_scans_require_employee()
    {
        AssertPolicy(
            typeof(AttendanceController).GetMethod(nameof(AttendanceController.GetQrCode))!,
            AuthorizationPolicies.BusinessOwner);
        AssertPolicy(
            typeof(AttendanceController).GetMethod(nameof(AttendanceController.GetTenantShifts))!,
            AuthorizationPolicies.BusinessOwner);
        AssertPolicy(
            typeof(AttendanceController).GetMethod(nameof(AttendanceController.Scan))!,
            AuthorizationPolicies.Employee);
        AssertPolicy(
            typeof(AttendanceController).GetMethod(nameof(AttendanceController.GetMyShifts))!,
            AuthorizationPolicies.Employee);
    }

    [Fact]
    public void Chat_requires_authentication_and_customer_policy_to_start_conversations()
    {
        Assert.NotEmpty(typeof(ChatController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true));
        Assert.NotEmpty(typeof(ChatHub)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true));
        AssertPolicy(
            typeof(ChatController).GetMethod(nameof(ChatController.StartConversation))!,
            AuthorizationPolicies.Customer);
        Assert.Null(typeof(Ayarla.Application.DTOs.Chat.CreateConversationDto)
            .GetProperty("TenantId"));
        Assert.Null(typeof(Ayarla.Application.DTOs.Chat.SendChatMessageDto)
            .GetProperty("TenantId"));
    }

    [Fact]
    public void Appointment_reminder_history_and_realtime_hub_require_customer_policy()
    {
        AssertPolicy(typeof(NotificationController), AuthorizationPolicies.Customer);
        AssertPolicy(typeof(NotificationHub), AuthorizationPolicies.Customer);
    }

    [Fact]
    public void Appointment_lifecycle_requires_tenant_staff_and_trusted_actor_context()
    {
        AssertPolicy(
            typeof(AppointmentLifecycleController),
            AuthorizationPolicies.AppointmentStaff);
        Assert.Null(typeof(AppointmentLifecycleTransitionDto).GetProperty("TenantId"));
        Assert.Null(typeof(AppointmentLifecycleTransitionDto).GetProperty("ActorUserId"));
        Assert.Null(typeof(AppointmentLifecycleTransitionDto).GetProperty("ActorType"));
        Assert.Null(typeof(CancelCustomerAppointmentDto).GetProperty("TenantId"));
        Assert.Null(typeof(CancelCustomerAppointmentDto).GetProperty("ActorUserId"));
        Assert.Null(typeof(DashboardController).GetMethod("UpdateStatus"));
    }

    [Fact]
    public void Push_device_registration_requires_an_authenticated_user()
    {
        Assert.NotEmpty(typeof(PushDeviceController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true));
        Assert.Empty(typeof(PushDeviceController)
            .GetCustomAttributes(typeof(AllowAnonymousAttribute), inherit: true));
    }

    [Fact]
    public void Account_security_is_authenticated_except_explicit_recovery_links()
    {
        Assert.NotEmpty(typeof(AccountSecurityController).GetCustomAttributes(typeof(AuthorizeAttribute), true));
        AssertRateLimited(typeof(AccountSecurityController));
        foreach (var name in new[] { nameof(AccountSecurityController.Forgot), nameof(AccountSecurityController.VerifyResetCode),
                     nameof(AccountSecurityController.Reset), nameof(AccountSecurityController.Verify) })
            AssertAnonymous(typeof(AccountSecurityController).GetMethod(name)!);
        foreach (var name in new[] { nameof(AccountSecurityController.Account), nameof(AccountSecurityController.Sessions),
                     nameof(AccountSecurityController.Change), nameof(AccountSecurityController.Revoke),
                     nameof(AccountSecurityController.RevokeAll), nameof(AccountSecurityController.Enroll), nameof(AccountSecurityController.Confirm) })
            Assert.Empty(typeof(AccountSecurityController).GetMethod(name)!.GetCustomAttributes(typeof(AllowAnonymousAttribute), true));
    }

    [Fact]
    public void Employee_portal_requires_employee_policy()
    {
        AssertPolicy(typeof(EmployeePortalController), AuthorizationPolicies.Employee);
    }

    [Fact]
    public void Platform_observability_requires_super_admin_policy()
    {
        AssertPolicy(typeof(PlatformAdminController), AuthorizationPolicies.PlatformAdmin);
    }

    [Fact]
    public void Customer_write_endpoints_require_customer_policy()
    {
        var bookAppointment = typeof(AppointmentController)
            .GetMethod(nameof(AppointmentController.BookAppointment));
        var listAppointments = typeof(AppointmentController)
            .GetMethod(nameof(AppointmentController.GetMine));
        var cancelAppointment = typeof(AppointmentController)
            .GetMethod(nameof(AppointmentController.Cancel));

        Assert.NotNull(bookAppointment);
        Assert.NotNull(listAppointments);
        Assert.NotNull(cancelAppointment);
        AssertPolicy(bookAppointment, AuthorizationPolicies.Customer);
        AssertPolicy(listAppointments, AuthorizationPolicies.Customer);
        AssertPolicy(cancelAppointment, AuthorizationPolicies.Customer);
        Assert.Contains(
            typeof(ReviewController).GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>(),
            attribute => attribute.Policy == AuthorizationPolicies.Customer);
    }

    [Fact]
    public void Queue_management_requires_staff_and_queue_entries_require_customer()
    {
        AssertPolicy(
            typeof(QueueController).GetMethod(nameof(QueueController.GetPolicy))!,
            AuthorizationPolicies.QueueStaff);
        AssertPolicy(
            typeof(QueueController).GetMethod(nameof(QueueController.ConfigurePolicy))!,
            AuthorizationPolicies.QueueStaff);
        AssertPolicy(
            typeof(QueueController).GetMethod(nameof(QueueController.DisablePolicy))!,
            AuthorizationPolicies.QueueStaff);
        AssertPolicy(
            typeof(QueueController).GetMethod(nameof(QueueController.GetStaffEntries))!,
            AuthorizationPolicies.QueueStaff);
        AssertPolicy(
            typeof(QueueController).GetMethod(nameof(QueueController.CallNext))!,
            AuthorizationPolicies.QueueStaff);
        AssertPolicy(
            typeof(QueueController).GetMethod(nameof(QueueController.StartService))!,
            AuthorizationPolicies.QueueStaff);
        AssertPolicy(
            typeof(QueueController).GetMethod(nameof(QueueController.CompleteService))!,
            AuthorizationPolicies.QueueStaff);
        AssertPolicy(
            typeof(QueueController).GetMethod(nameof(QueueController.Recall))!,
            AuthorizationPolicies.QueueStaff);
        AssertPolicy(
            typeof(QueueController).GetMethod(nameof(QueueController.MarkNoShow))!,
            AuthorizationPolicies.QueueStaff);
        AssertPolicy(
            typeof(QueueController).GetMethod(nameof(QueueController.ReturnToQueue))!,
            AuthorizationPolicies.QueueStaff);
        AssertPolicy(
            typeof(QueueController).GetMethod(nameof(QueueController.Join))!,
            AuthorizationPolicies.Customer);
        AssertPolicy(
            typeof(QueueController).GetMethod(nameof(QueueController.GetMine))!,
            AuthorizationPolicies.Customer);
        AssertPolicy(
            typeof(QueueController).GetMethod(nameof(QueueController.Cancel))!,
            AuthorizationPolicies.Customer);
    }

    [Fact]
    public void Public_entry_points_are_explicitly_anonymous()
    {
        AssertAnonymous(typeof(AuthController).GetMethod(nameof(AuthController.Register))!);
        AssertAnonymous(typeof(AuthController).GetMethod(nameof(AuthController.Login))!);
        AssertAnonymous(typeof(AuthController).GetMethod(nameof(AuthController.Refresh))!);
        AssertAnonymous(typeof(AuthController).GetMethod(nameof(AuthController.Revoke))!);
        AssertAnonymous(typeof(BusinessController));
        AssertAnonymous(typeof(LocationController));
        AssertAnonymous(typeof(DiscoveryController));
        AssertAnonymous(
            typeof(AppointmentController).GetMethod(nameof(AppointmentController.GetAvailableSlots))!);
        AssertAnonymous(typeof(ReviewController).GetMethod(nameof(ReviewController.GetReviews))!);
        AssertAnonymous(typeof(QueueController).GetMethod(nameof(QueueController.GetAvailability))!);
    }

    [Fact]
    public void Public_identity_entry_points_are_rate_limited()
    {
        AssertRateLimited(typeof(AuthController));
        AssertRateLimited(typeof(BusinessController));
        AssertRateLimited(typeof(LocationController));
    }

    [Fact]
    public void Public_marketplace_entry_points_are_rate_limited()
    {
        AssertRateLimited(typeof(DiscoveryController));
        AssertRateLimited(
            typeof(AppointmentController).GetMethod(nameof(AppointmentController.GetAvailableSlots))!);
        AssertRateLimited(typeof(ReviewController).GetMethod(nameof(ReviewController.GetReviews))!);
        AssertRateLimited(typeof(QueueController).GetMethod(nameof(QueueController.GetAvailability))!);
    }

    [Fact]
    public void Protected_management_contracts_do_not_accept_tenant_id()
    {
        var actionParameters = new[]
            {
                typeof(DashboardController),
                typeof(AnalyticsController),
                typeof(AppointmentLifecycleController)
            }
            .SelectMany(type => type.GetMethods())
            .SelectMany(method => method.GetParameters());

        Assert.DoesNotContain(
            actionParameters,
            parameter => string.Equals(parameter.Name, "tenantId", StringComparison.OrdinalIgnoreCase));
        Assert.Null(typeof(Ayarla.Application.DTOs.Appointment.CreateAppointmentDto)
            .GetProperty("TenantId"));
        Assert.Null(typeof(Ayarla.Application.DTOs.Review.CreateReviewDto)
            .GetProperty("TenantId"));
        Assert.Null(typeof(Ayarla.Application.DTOs.Discovery.PublicBusinessDto)
            .GetProperty("TenantId"));
    }

    private static void AssertAnonymous(System.Reflection.MemberInfo member)
    {
        Assert.NotEmpty(member.GetCustomAttributes(typeof(AllowAnonymousAttribute), inherit: true));
    }

    private static void AssertRateLimited(System.Reflection.MemberInfo member)
    {
        Assert.NotEmpty(member.GetCustomAttributes(typeof(EnableRateLimitingAttribute), inherit: true));
    }

    private static void AssertPolicy(System.Reflection.MemberInfo member, string policy)
    {
        Assert.Contains(
            member.GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>(),
            attribute => attribute.Policy == policy);
    }
}
