namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Email;

public sealed class EmailDeliveryException(Exception innerException) : Exception("Email delivery failed.", innerException);
