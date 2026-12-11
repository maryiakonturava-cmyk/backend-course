using FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Security;

public sealed class BCryptPasswordHasher : IPasswordHasher
{
    // prepared once; a missing account still costs one BCrypt check
    public string DummyHash { get; } = PasswordHasher.Hash(Guid.NewGuid().ToString());

    public string Hash(string password) => PasswordHasher.Hash(password);

    public bool Verify(string password, string hash) => PasswordHasher.Verify(password, hash);
}
