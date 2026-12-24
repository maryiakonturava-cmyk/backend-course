using Amazon.S3;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Email;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Storage;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Authentication;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Email;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Repositories;
using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // scoped DbContext; everything that holds it must be scoped too
        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("Default")));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRegistrationChallengeRepository, RegistrationChallengeRepository>();
        services.AddScoped<ILoginChallengeRepository, LoginChallengeRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IPermissionRepository, PermissionRepository>();
        services.AddScoped<IGrantRepository, GrantRepository>();
        services.AddScoped<IUserRoleRepository, UserRoleRepository>();
        services.AddScoped<IRbacPolicyRepository, RbacPolicyRepository>();

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection("Jwt"));
        services.AddOptions<SmtpOptions>()
            .Bind(configuration.GetSection("Smtp"));
        services.AddOptions<PhotoStorageOptions>()
            .Bind(configuration.GetSection("PhotoStorage"));

        services.TryAddSingleton(TimeProvider.System);
        services.AddMemoryCache();
        // singletons: stateless or internally synchronized, and they hold no scoped services
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<IFailedLoginLimiter, FailedLoginLimiter>();
        services.AddSingleton<SmtpEmailSender>();
        services.AddSingleton<IEmailSender>(provider => provider.GetRequiredService<SmtpEmailSender>());
        services.AddSingleton<ILoginEmailSender>(provider => provider.GetRequiredService<SmtpEmailSender>());
        // registered, so the container disposes it; created only when the S3 backend asks for it
        services.AddSingleton<IAmazonS3>(provider =>
            S3PhotoStorage.CreateClient(provider.GetRequiredService<IOptions<PhotoStorageOptions>>().Value.S3));
        services.AddSingleton<IPhotoStorage>(provider =>
            provider.GetRequiredService<IOptions<PhotoStorageOptions>>().Value.Backend switch
            {
                PhotoStorageBackend.Local => ActivatorUtilities.CreateInstance<LocalPhotoStorage>(provider),
                _ => ActivatorUtilities.CreateInstance<S3PhotoStorage>(provider)
            });

        return services;
    }
}
