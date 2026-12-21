using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RegistrationOptions>()
            .Bind(configuration.GetSection("Registration"))
            .Validate(options => !options.ConfirmationEnabled || !string.IsNullOrWhiteSpace(options.HmacKey),
                "Registration:HmacKey must be configured when confirmation is enabled.")
            .Validate(options => Enum.IsDefined(options.ConfirmationMethod),
                "Registration:ConfirmationMethod must be Otp or MagicLink.")
            .Validate(options => !options.ConfirmationEnabled
                    || options.ConfirmationMethod != ChallengeMethod.MagicLink
                    || (Uri.TryCreate(options.MagicLinkBaseUrl, UriKind.Absolute, out var baseUrl)
                        && (baseUrl.Scheme == Uri.UriSchemeHttp || baseUrl.Scheme == Uri.UriSchemeHttps)
                        && baseUrl.Fragment.Length == 0),
                "Registration:MagicLinkBaseUrl must be an absolute URL without a fragment when the magic link method is enabled.")
            .Validate(options => options.RegisterPermitPerMinute > 0 && options.ResendPermitPerMinute > 0 && options.ConfirmPermitPerMinute > 0,
                "Registration:RegisterPermitPerMinute, ResendPermitPerMinute and ConfirmPermitPerMinute must be positive.")
            .ValidateOnStart();
        // the cross-section checks (keys, JWT, frontend) live in the Api's AuthConfigurationValidator
        services.AddOptions<LoginOptions>()
            .Bind(configuration.GetSection("Login"))
            .ValidateOnStart();
        // a flat env var, not a section, so it is copied by hand
        services.AddOptions<RbacOptions>()
            .Configure(options => options.BootstrapAdminUserId = configuration[RbacOptions.BootstrapAdminUserIdKey])
            .Validate(options => string.IsNullOrWhiteSpace(options.BootstrapAdminUserId)
                    || Guid.TryParse(options.BootstrapAdminUserId, out _),
                "RBAC_BOOTSTRAP_ADMIN_USER_ID must be a GUID.")
            .ValidateOnStart();

        services.AddOptions<UserProfileOptions>()
            .Bind(configuration.GetSection("UserProfile"))
            .Validate(options => options.SelfReadPermitPerMinute > 0 && options.ForeignReadPermitPerMinute > 0,
                "UserProfile:SelfReadPermitPerMinute and ForeignReadPermitPerMinute must be positive.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<AuthAudit>();
        services.AddSingleton<UserProfileAudit>();
        services.AddSingleton<RbacAudit>();
        // singleton: holds the process-wide policy snapshot
        services.AddSingleton<RbacPolicyCache>();
        // scoped: they depend on the scoped repositories and unit of work
        services.AddScoped<IRegistrationService, RegistrationService>();
        services.AddScoped<ILoginService, LoginService>();
        services.AddScoped<IRbacBootstrapService, RbacBootstrapService>();
        services.AddScoped<IRbacAuthorizer, RbacAuthorizer>();
        services.AddScoped<IRbacAdminService, RbacAdminService>();
        services.AddScoped<IUserProfileService, UserProfileService>();

        return services;
    }
}
