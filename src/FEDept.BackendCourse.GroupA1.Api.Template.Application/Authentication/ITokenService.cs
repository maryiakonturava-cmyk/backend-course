using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Authentication;

public interface ITokenService
{
    // Время выпуска берётся из TimeProvider реализации. Перегрузки с явным issuedAt больше нет: её вызывали только
    // тесты, а они теперь подставляют свои часы (FixedTimeProvider) в JwtTokenService.
    TokenPair Issue(Guid userId);

    Task<TokenValidation> ValidateAsync(string? token, TokenUse use);
}
