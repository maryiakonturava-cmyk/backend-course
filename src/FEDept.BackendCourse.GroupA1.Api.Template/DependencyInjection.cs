using System.Globalization;
using System.Threading.RateLimiting;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Users;
using FEDept.BackendCourse.GroupA1.Api.Template.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Authorization;
using FEDept.BackendCourse.GroupA1.Api.Template.Contracts;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Storage;
using FEDept.BackendCourse.GroupA1.Api.Template.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;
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

        // Доверенные обратные прокси (nginx, балансировщик, ingress). Прокси принимает HTTPS, сам расшифровывает его
        // («снимает TLS») и передаёт запрос в API по обычному HTTP, добавляя заголовки X-Forwarded-For (настоящий IP
        // клиента) и X-Forwarded-Proto (настоящая схема, https). По умолчанию .NET верит этим заголовкам только от
        // loopback-адреса. Если прокси стоит в другом контейнере или на другой машине, заголовки игнорируются, и тогда:
        //  - все клиенты выглядят как один IP прокси: лимиты запросов становятся общими на всех, а FailedLoginLimiter
        //    после 5 неверных паролей от злоумышленника блокирует вход и настоящему владельцу аккаунта;
        //  - Request.IsHttps равен false, и HttpsOnlyMiddleware отвечает 400 на каждый запрос к /auth.
        // Поэтому диапазоны прокси задаются в конфигурации, а не в коде: ForwardedHeaders:KnownNetworks — список CIDR,
        // например в .env: ForwardedHeaders__KnownNetworks__0=10.0.0.0/8. Указывайте только сети, где стоят ваши
        // прокси: клиент из доверенной сети может подставить в заголовок любой IP.
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            foreach (var value in configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [])
            {
                // Опечатка в адресе должна остановить запуск, а не тихо оставить прокси недоверенным.
                if (!System.Net.IPNetwork.TryParse(value, out var network))
                {
                    throw new InvalidOperationException(
                        $"ForwardedHeaders:KnownNetworks contains '{value}', which is not a CIDR range such as 10.0.0.0/8.");
                }

                options.KnownIPNetworks.Add(network);
            }
        });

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
            options.AddPolicy(UsersProfilePolicy, context => UserReadPartition(context, UsersProfilePolicy));
            options.AddPolicy(UsersPhotoPolicy, context => UserReadPartition(context, UsersPhotoPolicy));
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
                else if (policy is UsersProfilePolicy or UsersPhotoPolicy)
                {
                    var (actor, isSelf) = UserReadCaller(http);
                    http.RequestServices.GetRequiredService<UserProfileAudit>().ProfileRead(
                        policy == UsersProfilePolicy ? "profile" : "photo", isSelf, actor, null, "rate_limited", null, 0);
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

    public const string UsersProfilePolicy = "users-profile";
    public const string UsersPhotoPolicy = "users-photo";

    // runs after authentication: a signed-in caller gets own and foreign budgets keyed by user;
    // a guest is never limited, so it always ends with 401 and never touches a user's budget
    private static RateLimitPartition<string> UserReadPartition(HttpContext context, string policy)
    {
        var limits = context.RequestServices.GetRequiredService<IOptions<UserProfileOptions>>().Value;
        var (actor, isSelf) = UserReadCaller(context);
        return actor is null
            ? RateLimitPartition.GetNoLimiter($"{policy}:guest")
            : PerMinute(isSelf == true
                ? ($"{policy}:self:{actor}", limits.SelfReadPermitPerMinute)
                : ($"{policy}:foreign:{actor}", limits.ForeignReadPermitPerMinute));
    }

    private static (Guid? Actor, bool? IsSelf) UserReadCaller(HttpContext context)
    {
        if (!Guid.TryParse(context.User.FindFirst("sub")?.Value, out var actor))
        {
            return (null, null);
        }

        return (actor, context.Request.RouteValues["userId"] is string target && UserIds.IsSelf(target, actor));
    }

    private static RateLimitPartition<string> PerIpPerMinute(HttpContext context, string policy, int permitLimit) =>
        PerMinute(($"{policy}:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}", permitLimit));

    private static RateLimitPartition<string> PerMinute((string Key, int PermitLimit) partition) =>
        RateLimitPartition.GetFixedWindowLimiter(
            partition.Key,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = partition.PermitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
}
