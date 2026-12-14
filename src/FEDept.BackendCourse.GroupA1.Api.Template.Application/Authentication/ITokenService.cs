using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;

public interface ITokenService
{
    TokenPair Issue(Guid userId);

    TokenPair Issue(Guid userId, DateTimeOffset issuedAt);

    Task<TokenValidation> ValidateAsync(string? token, TokenUse use);
}
