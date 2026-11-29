using Kootam.Framework.Domain.Contracts;
using Kootam.Framework.Infrastructure.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kootam.Framework.Infrastructure.Persistence;

public class UnitOfWork<TDbContext>(BaseCommandDbContext<TDbContext> context) : IUnitOfWork, IDisposable
    where TDbContext:DbContext
{
    private IDbContextTransaction? _transaction;

    public IDbContextTransaction BeginTransaction()
    {
        EnsureUserTransactionSupported();
        _transaction = context.Database.BeginTransaction();
        return _transaction;
    }

    public async Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        EnsureUserTransactionSupported();
        _transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        return _transaction;
    }

    public bool CommitTransaction()
    {
        int result = context.SaveChanges();
        _transaction?.Commit();
        _transaction = null;
        context.DispatchAfterCommitAsync().GetAwaiter().GetResult();
        return result > 0;
    }

    public async Task<bool> CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        int result = await context.SaveChangesAsync(cancellationToken);
        if (_transaction is not null)
        {
            await _transaction.CommitAsync(cancellationToken);
        }

        _transaction = null;
        await context.DispatchAfterCommitAsync(cancellationToken);
        return result > 0;
    }

    public void Dispose()
    {
        _transaction?.Dispose();
    }

    public void Rollback()
    {
        _transaction?.Rollback();
        _transaction = null;

    }

    /// <summary>
    /// Runs <paramref name="action"/> and <c>SaveChanges</c> in one transaction inside the context execution strategy.
    /// A retrying strategy may invoke <paramref name="action"/> again after a transient failure, so the action must tolerate that.
    /// </summary>
    public async Task ExecuteInTransactionAsync(Func<Task> action, CancellationToken cancellationToken = default)
    {
        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async token =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(token);
            try
            {
                await action();
                await context.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
                await context.DispatchAfterCommitAsync(token);
            }
            catch
            {
                await transaction.RollbackAsync(token);
                throw;
            }
        }, cancellationToken);
    }

    private void EnsureUserTransactionSupported()
    {
        var strategy = context.Database.CreateExecutionStrategy();
        if (!strategy.RetriesOnFailure)
            return;

        throw new InvalidOperationException(
            "BeginTransaction cannot start a user transaction while the execution strategy retries failures. Use ExecuteInTransactionAsync so the transaction runs inside CreateExecutionStrategy().");
    }
}
