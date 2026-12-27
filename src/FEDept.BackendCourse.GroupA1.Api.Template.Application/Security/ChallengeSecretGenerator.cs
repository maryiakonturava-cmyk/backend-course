using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models.Entities;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Security;

// Секрет для challenge (подтверждения по email): 6-значный OTP или 32 случайных байта для magic link.
// Раньше одинаковая функция GenerateSecret была и в RegistrationService, и в LoginService. Если поменять формат
// в одной копии (например, длину токена), проверка формата запроса для другой сломалась бы незаметно.
public static class ChallengeSecretGenerator
{
    public static string Generate(ChallengeMethod method) =>
        method == ChallengeMethod.MagicLink ? MagicLinkTokenGenerator.Generate() : OtpGenerator.Generate();
}
