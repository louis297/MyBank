using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Tests.Support;

/// <summary>Does something once, just before the nth statement that its contexts send: so another request commits between two reads.</summary>
internal sealed class BeforeAStatement(int nth, Func<Task> something) : DbCommandInterceptor
{
    private int _sent;

    public bool Happened => _sent >= nth;

    /// <summary>Contexts of the payments module's store with this between their statements.</summary>
    public ModuleContexts<PaymentsDbContext> Contexts(string payments) =>
        new(payments, options => new PaymentsDbContext(new DbContextOptionsBuilder<PaymentsDbContext>(options).AddInterceptors(this).Options));

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await Next();
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await Next();
        return result;
    }

    private async Task Next()
    {
        if (++_sent == nth)
        {
            await something();
        }
    }
}
