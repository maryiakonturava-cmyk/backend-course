namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

public sealed class UniqueConstraintViolationException(Exception innerException)
    : Exception("A unique constraint was violated.", innerException);
