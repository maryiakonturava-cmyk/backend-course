namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Authentication;

public sealed class TokenSigningException(Exception innerException) : Exception("Token signing failed.", innerException);
