using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;

public partial class AppDbContext
{
    public DbSet<User> Users => Set<User>();

    public DbSet<RegistrationChallenge> RegistrationChallenges => Set<RegistrationChallenge>();

    public DbSet<LoginChallenge> LoginChallenges => Set<LoginChallenge>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<PermissionAction> PermissionActions => Set<PermissionAction>();

    public DbSet<Grant> Grants => Set<Grant>();

    public DbSet<GrantAction> GrantActions => Set<GrantAction>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<RbacPolicyState> RbacPolicyStates => Set<RbacPolicyState>();
}
