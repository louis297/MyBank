namespace MyBank.FineractStandIn.Tests.Support;

/// <summary>A stand-in with one product CNZD, whose control account is 3, one account and the business date 2026-12-06.</summary>
internal sealed class Bank : IAsyncDisposable
{
    public const string Number = "99-0001-0000002-000";

    public static readonly DateOnly Today = new(2026, 12, 6);

    private Bank(StandIn standIn)
    {
        StandIn = standIn;
        StandIn.BusinessDate = Today;
        Product = standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3);
        Account = standIn.AddAccount(Number, Product);
        Call = new Caller(standIn);
    }

    public StandIn StandIn { get; }

    public long Product { get; }

    public StandInAccount Account { get; }

    public Caller Call { get; }

    public static async Task<Bank> Open() => new(await StandIn.Start());

    public async ValueTask DisposeAsync()
    {
        Call.Dispose();
        await StandIn.DisposeAsync();
    }
}
