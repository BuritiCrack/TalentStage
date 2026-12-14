using LogisticoWebAPI.Shared.Entities;
using Microsoft.EntityFrameworkCore;

namespace LogisticoWebAPI.Backend.Data;

// Every member addition and capacity edit must use this same database boundary.
public static class WorkGroupCapacityLock
{
    public static Task<T> ExecuteAsync<T>(DataContext context, int groupId, Func<Task<T>> action, Func<T, bool> succeeded)
    {
        // InMemory verifies rules only; it provides no production concurrency guarantee.
        if (context.Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory") return action();
        if (!context.Database.IsSqlServer())
            throw new NotSupportedException("La coordinación de cupos requiere SQL Server.");

        // Honor the provider's configured execution strategy; do not introduce a retry budget.
        return context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync();
            // Parameterized group-row/range lock, held through validation, count, save and commit.
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT [Id] FROM [WorkGroups] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {groupId}");
            // A scoped context may already track this row. Never validate an old capacity/owner.
            var tracked = context.ChangeTracker.Entries<WorkGroup>().SingleOrDefault(e => e.Entity.Id == groupId);
            if (tracked is not null) await tracked.ReloadAsync();
            var result = await action();
            if (succeeded(result)) await transaction.CommitAsync();
            // Disposal rolls back validation/error results, as well as thrown exceptions.
            return result;
        });
    }
}
