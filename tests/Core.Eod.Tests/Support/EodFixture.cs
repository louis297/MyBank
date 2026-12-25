using MyBank.Channels.Tests.Support;
using MyBank.Core.Ledger.Tests.Support;

namespace MyBank.Core.Eod.Tests.Support;

/// <summary>What the tests of Core.Eod share, beside what the tests of the ledger do: EOD over the test's database, and what it logs and counts.</summary>
public abstract class EodFixture : LedgerFixture
{
    [TearDown]
    public void LetTheMeterGo() => Meter.Dispose();

    protected EodMeter Meter { get; } = new();

    protected ListLogger<EodTick> EodLog { get; } = new();

    protected EodTick Eod(TimeSpan? lockTimeout = null) => new(Reading, RequestsForEod(), Closing(lockTimeout), Meter.Factory, EodLog);
}
