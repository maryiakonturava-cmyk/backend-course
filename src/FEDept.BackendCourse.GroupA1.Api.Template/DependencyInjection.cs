using System.Globalization;
using System.Threading.RateLimiting;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Authorization;
using FEDept.BackendCourse.GroupA1.Api.Template.Contracts;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Storage;
using FEDept.BackendCourse.GroupA1.Api.Template.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace FEDept.BackendCourse.GroupA1.Api.Template;

public static class DependencyInjection
{
    public static IServiceCollection AddApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<FrontendOptions>()
            .Bind(configuration.GetSection("Frontend"));
        services.AddSingleton<IValidateOptions<LoginOptions>, AuthConfigurationValidator>();
        services.AddOptions<PhotoStorageOptions>().ValidateOnStart();
        services.AddSingleton<IValidateOptions<PhotoStorageOptions>, PhotoStorageValidator>();
        services.AddOptions<PublicApiOptions>()
            .Configure(options => options.BaseUrl = PublicApiOptions.Normalize(configuration[PublicApiOptions.Key]))
            .Validate(options => PublicApiOptions.IsValid(options.BaseUrl),
                $"{PublicApiOptions.Key} must be an absolute https URL without a query or fragment.")
            .ValidateOnStart();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("register", context => PerIpPerMinute(context, "register",
                context.RequestServices.GetRequiredService<IOptions<RegistrationOptions>>().Value.RegisterPermitPerMinute));
            options.AddPolicy("register-resend", context => PerIpPerMinute(context, "register-resend",
                context.RequestServices.GetRequiredService<IOptions<RegistrationOptions>>().Value.ResendPermitPerMinute));
            options.AddPolicy("register-confirm", context => PerIpPerMinute(context, "register-confirm",
                context.RequestServices.GetRequiredService<IOptions<RegistrationOptions>>().Value.ConfirmPermitPerMinute));
            options.AddPolicy("login", context => PerIpPerMinute(context, "login",
                context.RequestServices.GetRequiredService<IOptions<LoginOptions>>().Value.LoginPermitPerMinute));
            options.AddPolicy("refresh", context => PerIpPerMinute(context, "refresh",
                context.RequestServices.GetRequiredService<IOptions<LoginOptions>>().Value.RefreshPermitPerMinute));
            options.OnRejected = async (context, ct) =>
            {
                var http = context.HttpContext;
                var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait)
                    ? (int)Math.Ceiling(wait.TotalSeconds)
                    : 60;
                http.Response.Headers.RetryAfter = retryAfter.ToString(CultureInfo.InvariantCulture);
                var audit = http.RequestServices.GetRequiredService<AuthAudit>();
                var policy = http.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
                if (policy == "login")
                {
                    audit.Login(null, null, "rate_limited_ip");
                }
                else if (policy == "refresh")
                {
                    audit.Refresh(null, "failure", "rate_limited_ip");
                }

                await http.Response.WriteAsJsonAsync(ErrorResponses.TooManyRequests(retryAfter), ct);
            };
        });

        services.AddSingleton<AuthCookies>();
        services.AddAuthentication(AccessCookieAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, AccessCookieAuthenticationHandler>(AccessCookieAuthenticationHandler.SchemeName, null);
        services.AddAuthorization();
        // scoped: it reads the policy through the scoped IRbacAuthorizer
        services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddSingleton<IAuthorizationHandler, ReceiptAuthorizationHandler>();
        // replaces the default handler to write the 403 and 503 bodies
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, RbacAuthorizationResultHandler>();
        services.AddHostedService<RbacStartupService>();
        // one instance serves both the startup log and the health check
        services.AddSingleton<RouteDeclarationCheck>();
        services.AddHostedService(provider => provider.GetRequiredService<RouteDeclarationCheck>());
        services.AddCors();
        services.AddOptions<CorsOptions>().Configure<IOptions<FrontendOptions>>((cors, frontend) =>
        {
            if (frontend.Value.Origin.Length > 0)
            {
                cors.AddDefaultPolicy(policy => policy
                    .WithOrigins(frontend.Value.Origin)
                    .AllowCredentials()
                    .WithHeaders("Content-Type", CsrfMiddleware.HeaderName)
                    .WithMethods("GET", "POST", "PUT", "DELETE"));
            }
        });
        services.AddExceptionHandler<DependencyFailureHandler>();
        services.AddProblemDetails();
        services.AddControllers().AddJsonOptions(options => options.AllowInputFormatterExceptionMessages = false);

        // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
        services.AddOpenApi();
        services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>()
            .AddCheck<RbacPolicyHealthCheck>("rbac")
            .AddCheck<RouteDeclarationCheck>("routes");

        return services;
    }

    private static RateLimitPartition<string> PerIpPerMinute(HttpContext context, string policy, int permitLimit) =>
        RateLimitPartition.GetFixedWindowLimiter(
            $"{policy}:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
}
