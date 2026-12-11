namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;

public interface IPasswordHasher
{
    string DummyHash { get; }
    string Hash(string password);
    bool Verify(string password, string hash);
}
