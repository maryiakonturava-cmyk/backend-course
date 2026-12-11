using FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Tests;

public sealed class DependencyBoundaryTests
{
    [Fact]
    public void Infrastructure_DoesNotReferenceApi()
    {
        var references = typeof(AppDbContext).Assembly.GetReferencedAssemblies();

        Assert.DoesNotContain(references, reference =>
            reference.Name!.Equals("BackendCourse.Api", StringComparison.Ordinal));
    }
}
