using FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Persistence;

public sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    public async Task<IAuthTransaction> BeginTransactionAsync(CancellationToken ct) =>
        new AuthTransaction(await db.Database.BeginTransactionAsync(ct));

    public async Task SaveChangesAsync(CancellationToken ct) => await db.SaveChangesAsync(ct);

    public Task CommitTransactionAsync(CancellationToken ct) => db.Database.CommitTransactionAsync(ct);

    private sealed class AuthTransaction(IDbContextTransaction transaction) : IAuthTransaction
    {
        public Task CommitAsync(CancellationToken ct) => transaction.CommitAsync(ct);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
