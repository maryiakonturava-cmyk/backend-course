using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Storage;

public interface IPhotoStorage
{
    // a Found result holds an open stream; the caller disposes it
    Task<PhotoObjectRead> ReadAsync(string key, CancellationToken ct);
}
