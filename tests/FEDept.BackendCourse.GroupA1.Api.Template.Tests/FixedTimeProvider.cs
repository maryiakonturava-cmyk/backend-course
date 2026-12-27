namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests;

// Часы, которые всегда показывают заданный момент. Тесты подставляют их в JwtTokenService, чтобы выпустить токен
// «в прошлом» (например, уже просроченный), не держа ради этого отдельный метод в продовом ITokenService.
internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
