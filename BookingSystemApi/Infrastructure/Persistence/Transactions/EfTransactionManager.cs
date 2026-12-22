using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Persistence.Transactions;

public class EfTransactionManager(AppDbContext dbContext, ILogger<EfTransactionManager> logger) : ITransactionManager
{
    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        Func<CancellationToken, Task<bool>> verifySucceeded,
        CancellationToken ct = default)
    {
        var strategy = dbContext.Database.CreateExecutionStrategy();

        var isRetry = false;

        try
        {
            return await strategy.ExecuteInTransactionAsync(
                operation: async token =>
                {
                    token.ThrowIfCancellationRequested();

                    if (isRetry)
                    {
                        dbContext.ChangeTracker.Clear();
                    }

                    isRetry = true;

                    return await operation(token);
                },
                verifySucceeded: async token =>
                {
                    dbContext.ChangeTracker.Clear();

                    return await verifySucceeded(token);
                },
                cancellationToken: ct);
        }
        catch (OperationCanceledException)
            when (ct.IsCancellationRequested)
        {
            dbContext.ChangeTracker.Clear();
            throw;
        }
        catch (Exception ex)
        {
            dbContext.ChangeTracker.Clear();

            logger.LogError(ex, "Transaction execution failed.");

            throw;
        }
    }
}
