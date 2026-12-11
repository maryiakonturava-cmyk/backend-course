using System.Globalization;
using System.Threading.RateLimiting;
using FEDept.BackendCourse.GroupA1.Api.Template.Api.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Api.Contracts;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Email;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Registration;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Email;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

DotNetEnv.Env.NoClobber().TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddOptions<RegistrationOptions>()
    .Bind(builder.Configuration.GetSection("Registration"))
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
builder.Services.AddRateLimiter(options =>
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
builder.Services.AddOptions<SmtpOptions>()
    .Bind(builder.Configuration.GetSection("Smtp"));
builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection("Jwt"));
builder.Services.AddOptions<FrontendOptions>()
    .Bind(builder.Configuration.GetSection("Frontend"));
builder.Services.AddOptions<LoginOptions>()
    .Bind(builder.Configuration.GetSection("Login"))
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<LoginOptions>, AuthConfigurationValidator>();
builder.Services.AddSingleton<ITokenService, JwtTokenService>();
builder.Services.AddSingleton<AuthAudit>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IFailedLoginLimiter, FailedLoginLimiter>();
builder.Services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
builder.Services.AddSingleton<IChallengeSecrets, ChallengeSecrets>();
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddScoped<IRegistrationRepository, RegistrationRepository>();
builder.Services.AddScoped<ILoginRepository, LoginRepository>();
builder.Services.AddSingleton<AuthCookies>();
builder.Services.AddScoped<ILoginService, LoginService>();
builder.Services.AddAuthentication(AccessCookieAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, AccessCookieAuthenticationHandler>(AccessCookieAuthenticationHandler.SchemeName, null);
builder.Services.AddAuthorization();
builder.Services.AddCors();
builder.Services.AddOptions<CorsOptions>().Configure<IOptions<FrontendOptions>>((cors, frontend) =>
{
    if (frontend.Value.Origin.Length > 0)
    {
        cors.AddDefaultPolicy(policy => policy
            .WithOrigins(frontend.Value.Origin)
            .AllowCredentials()
            .WithHeaders("Content-Type", CsrfMiddleware.HeaderName)
            .WithMethods("GET", "POST"));
    }
});
builder.Services.AddExceptionHandler<DependencyFailureHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddScoped<IRegistrationService, RegistrationService>();
builder.Services.AddSingleton<SmtpEmailSender>();
builder.Services.AddSingleton<IEmailSender>(services => services.GetRequiredService<SmtpEmailSender>());
builder.Services.AddSingleton<ILoginEmailSender>(services => services.GetRequiredService<SmtpEmailSender>());
builder.Services.AddControllers().AddJsonOptions(options => options.AllowInputFormatterExceptionMessages = false);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>();

var app = builder.Build();
_ = app.Services.GetRequiredService<IPasswordHasher>().DummyHash;

if (app.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Database:ApplyMigrations"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseExceptionHandler(new ExceptionHandlerOptions { SuppressDiagnosticsCallback = _ => false });
// .NET trusts loopback proxies by default; set KnownIPNetworks for production proxy ranges.
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseMiddleware<HttpsOnlyMiddleware>();
}
app.UseHttpsRedirection();
app.UseRouting();
app.UseCors();
app.UseMiddleware<CsrfMiddleware>();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.MapHealthChecks("/health")
    .WithName("GetHealth");

app.Run();

static RateLimitPartition<string> PerIpPerMinute(HttpContext context, string policy, int permitLimit) =>
    RateLimitPartition.GetFixedWindowLimiter(
        $"{policy}:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });

public partial class Program;
