using MyBank.FineractStandIn;

namespace MyBank.Migration.Extract.Tests.Support;

/// <summary>
/// "The small bank" of the MG4 spec, which a test puts into a stand-in: three customers, of whom one is an entity and one
/// has two identifiers; five accounts on two products in two currencies, of which one is closed, one is blocked for debits,
/// one was never approved and one never held money; the business date 2026-12-06 with 2026-12-05 closed, the job run, and a
/// figure of interest as at 2026-12-05 for each active account that has held money.
/// </summary>
internal sealed class SmallBank
{
    public static readonly DateOnly Closed = new(2026, 12, 5);
    public static readonly DateOnly Open = new(2026, 12, 6);

    /// <summary>On SNZD, with deposits, withdrawals, one of them undone, interest and tax, a hold that was released and one in place.</summary>
    public const string Used = "99-0001-0000010-000";

    /// <summary>On SUSD, and blocked for debits.</summary>
    public const string Blocked = "99-0001-0000029-001";

    /// <summary>On SNZD, paid out and closed on 2026-11-20 with interest that was never posted.</summary>
    public const string PaidOut = "99-0001-0000037-000";

    /// <summary>On SNZD, applied for and never approved.</summary>
    public const string Applied = "99-0001-0000045-000";

    /// <summary>On SNZD, active, and never held money.</summary>
    public const string Unused = "99-0001-0000053-000";

    private readonly StandIn _bank;
    private readonly Dictionary<string, StandInAccount> _accounts = [];

    private SmallBank(StandIn bank) => _bank = bank;

    public StandInAccount this[string number] => _accounts[number];

    public StandInCustomer Entity { get; private set; } = null!;

    public StandInCustomer Person { get; private set; } = null!;

    public StandInCustomer Other { get; private set; } = null!;

    public long Savings { get; private set; }

    /// <summary>
    /// Fills a stand-in. Fineract's ids begin at <paramref name="firstId"/>, and with <paramref name="reversed"/> everything
    /// is opened in the other order: the bank is the same, and Fineract's ids and the order of its answers are not. The person has
    /// a passport beside a tax number, which stops the transform (MG9 R7), unless <paramref name="withPassport"/> is false.
    /// </summary>
    public static SmallBank Fill(StandIn bank, long firstId = 1, bool reversed = false, bool withPassport = true)
    {
        var small = new SmallBank(bank) { _withPassport = withPassport };
        bank.NextCustomerId = bank.NextIdentifierId = bank.NextTransactionId = bank.NextEntryId = bank.NextTaxGroupId = firstId;
        InOrder(reversed, () => small.OpenProduct("SNZD", firstId, reversed), () => small.OpenProduct("SUSD", firstId, reversed));
        InOrder(reversed, small.OpenEntity, small.OpenPerson, small.OpenOther);
        var next = firstId;
        void Open(string number, long product, StandInCustomer customer) => small._accounts.Add(number, bank.AddAccount(number, product, next++, customer).OpenedOn(First));
        InOrder(
            reversed,
            () => Open(Used, small.Savings, small.Person),
            () => Open(Blocked, small._dollars, small.Entity),
            () => Open(PaidOut, small.Savings, small.Person),
            () => Open(Applied, small.Savings, small.Other),
            () => Open(Unused, small.Savings, small.Other));
        InOrder(reversed, small.UseTheUsedOne, small.UseTheBlockedOne, small.UseThePaidOutOne);
        (small[Applied].ApprovedOn, small[Applied].ActivatedOn) = (null, null);
        bank.BusinessDate = SmallBank.Open;
        bank.RunJob();
        return small;
    }

    private static readonly DateOnly First = new(2026, 11, 1);

    private long _dollars;

    private bool _withPassport;

    private static void InOrder(bool reversed, params Action[] actions)
    {
        foreach (var action in reversed ? actions.Reverse() : actions)
        {
            action();
        }
    }

    private void OpenProduct(string shortName, long firstId, bool reversed)
    {
        var dollars = shortName == "SUSD";
        var id = firstId + (dollars == reversed ? 0 : 1);
        var chart = firstId + (dollars == reversed ? 0 : 8);
        if (dollars)
        {
            _dollars = _bank.AddProduct(shortName, "Savings account (USD)", "USD", 1.825m, _bank.AddChart("USD", chart).Accounting, id: id);
            return;
        }

        var (accounting, taxPayable) = _bank.AddChart("NZD", chart);
        var tax = _bank.AddTaxGroup("Withholding tax (NZD)", new StandInTaxComponent("Withholding tax 17.5% (NZD)", 17.5m, taxPayable, new DateOnly(2009, 1, 1)));
        Savings = _bank.AddProduct(shortName, "Savings account (NZD)", "NZD", 3.65m, accounting, tax, id);
    }

    private void OpenEntity() => Entity = _bank.AddEntity("C000001", "Demo One Limited", First);

    private void OpenPerson()
    {
        Person = _bank.AddPerson("C000002", "Zoë", "O'Neil", First).AddIdentifier("IRD number", "49-091-850");
        if (_withPassport)
        {
            Person.AddIdentifier("Passport", "LA\"123");
        }
    }

    private void OpenOther() => Other = _bank.AddPerson("C000003", "David", "White", First);

    private void On(int month, int day) => _bank.BusinessDate = new DateOnly(2026, month, day);

    private void UseTheUsedOne()
    {
        var used = this[Used];
        On(11, 1);
        used.Deposit(1000m, externalId: "GEN-20261101-00001");
        On(11, 3);
        var hold = used.Hold(100m);
        On(11, 4);
        used.Release(hold);
        On(11, 10);
        used.Withdraw(200.50m, externalId: "GEN-20261110-00001");
        On(11, 12);
        var undone = used.Withdraw(50m, externalId: "GEN-20261112-00001");
        On(11, 13);
        used.Undo(undone);
        On(12, 1);
        used.PostInterest(2.66m);
        used.WithholdTax(0.47m);
        On(12, 3);
        used.Hold(25m);
        used.ShowsInterest(0.40m, Closed);
    }

    private void UseTheBlockedOne()
    {
        On(11, 2);
        this[Blocked].Deposit(500m, externalId: "GEN-20261102-00001");
        this[Blocked].Block(AccountBlock.Debits);
        this[Blocked].ShowsInterest(0.85m, Closed);
    }

    private void UseThePaidOutOne()
    {
        On(11, 5);
        this[PaidOut].Deposit(3000m, externalId: "GEN-20261105-00001");
        On(11, 20);
        this[PaidOut].Withdraw(3000m, externalId: "GEN-20261120-00001");
        this[PaidOut].Close(new DateOnly(2026, 11, 20));
        this[PaidOut].ShowsInterest(4.43m, new DateOnly(2026, 11, 20));
    }
}
