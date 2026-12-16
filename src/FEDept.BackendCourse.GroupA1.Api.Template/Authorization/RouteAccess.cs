namespace FEDept.BackendCourse.GroupA1.Api.Template.Authorization;

// the only code that interprets access declarations
public static class RouteAccess
{
    public static bool IsStateChanging(HttpRequest request) =>
        !HttpMethods.IsGet(request.Method)
        && !HttpMethods.IsHead(request.Method)
        && !HttpMethods.IsOptions(request.Method)
        && !HttpMethods.IsTrace(request.Method);
}
