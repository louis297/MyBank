using Microsoft.EntityFrameworkCore;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Customers;

/// <summary>What making a corporate customer answered (CH3 R9).</summary>
public enum MakeCorporateCustomerOutcome
{
    /// <summary>No corporate customer had the id, and now one has.</summary>
    Made,

    /// <summary>A corporate customer has the id. Nothing changed.</summary>
    AlreadyThere,

    /// <summary>The text is no corporate customer id. Nothing was read.</summary>
    NotACorporateCustomerId,

    /// <summary>The store did not grant a lock in three runs (CH2 R9).</summary>
    TryAgainLater,
}

/// <summary>The use case that makes a corporate customer (CH3 R9), in one transaction of the channels module schema.</summary>
public sealed class CorporateCustomerMaking(ModuleContexts<ChannelsDbContext> contexts, TimeProvider time)
{
    public async Task<MakeCorporateCustomerOutcome> Make(string corporateCustomerId, string operatorName, CancellationToken cancellationToken)
    {
        if (!CorporateCustomerId.TryOf(corporateCustomerId, out var id))
        {
            return MakeCorporateCustomerOutcome.NotACorporateCustomerId;
        }

        var outcome = await contexts.Run(
            async (context, token) =>
            {
                // The range lock keeps a second request for the id waiting until this one has committed, so it finds
                // the row this one wrote and is answered as a repeat.
                var found = await context.CorporateCustomers
                    .FromSql($"SELECT * FROM channels.CorporateCustomer WITH (UPDLOCK, HOLDLOCK) WHERE CorporateCustomerId = {id.Text}")
                    .SingleOrDefaultAsync(token);
                if (found is not null)
                {
                    return MakeCorporateCustomerOutcome.AlreadyThere;
                }

                context.CorporateCustomers.Add(new CorporateCustomerRecord
                {
                    CorporateCustomerId = id.Text,
                    MadeAt = time.GetUtcNow(),
                    MadeBy = operatorName,
                });
                await context.SaveChangesAsync(token);
                return MakeCorporateCustomerOutcome.Made;
            },
            cancellationToken);

        return outcome is UseCaseOutcome<MakeCorporateCustomerOutcome>.Done done ? done.Value : MakeCorporateCustomerOutcome.TryAgainLater;
    }
}
