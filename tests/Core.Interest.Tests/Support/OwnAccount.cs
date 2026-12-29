using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;
using static MyBank.Core.Interest.Tests.Support.WholeNumbers;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>A posting that a test made, in cents, below zero for a debit. An interest payment has no id: the bank made it.</summary>
internal sealed record Made(PostingId? Id, int Booked, int Value, long Cents)
{
    public bool Reverses { get; init; }

    public bool IsReversed { get; set; }
}

/// <summary>An account as a test keeps it: what was posted to it, and what it earned by that. Its days are those of <see cref="InterestFixture.Day"/>.</summary>
/// <param name="number">Its account number.</param>
/// <param name="product">The product that it runs under.</param>
/// <param name="customer">Its customer.</param>
/// <param name="openedOn">The day on which it was opened, which is the first that it earns on.</param>
internal sealed class OwnAccount(AccountNumber number, OwnProduct product, OwnCustomer customer, int openedOn = 1)
{
    /// <summary>What was paid or written off of all that it earned.</summary>
    private long _settled;

    public AccountNumber Number => number;

    public OwnProduct Product => product;

    public OwnCustomer Customer => customer;

    public int OpenedOn { get; } = openedOn;

    /// <summary>The day on which it was closed, when it was. It earns nothing on that day.</summary>
    public int? ClosedOn { get; private set; }

    public bool IsClosed => ClosedOn is not null;

    /// <summary>The withholdings that it is to have had, each as the number of the tax data record, the treatment, the rate and the tax.</summary>
    public List<(int? TaxData, string Treatment, decimal? Rate, decimal Tax)> Withheld { get; } = [];

    public List<Made> Postings { get; } = [];

    public bool IsDormant { get; private set; }

    /// <summary>The day since which nobody has used it. The first is the day on which it was opened.</summary>
    public int UnusedSince { get; private set; } = openedOn;

    public int TimesMadeDormant { get; private set; }

    public int TimesOpenedAgain { get; private set; }

    /// <summary>How often it was not paid on a first of a month, because of what was booked back on it.</summary>
    public int TimesPassedOver { get; private set; }

    /// <summary>The interest payments that it is to have had, each as its date, the accrued interest and the money.</summary>
    public List<(BusinessDate Date, string Accrued, decimal Amount)> Paid { get; } = [];

    /// <summary>What the bank is to have written off, each as its date, the accrued interest and the money.</summary>
    public List<(BusinessDate Date, string Accrued, decimal Amount)> WrittenOff { get; } = [];

    public long Balance => Postings.Sum(posting => posting.Cents);

    /// <summary>A posting that a customer asked for, on the day on which it was booked, whatever day it counts from.</summary>
    public void Uses(Made posting)
    {
        Postings.Add(posting);
        UnusedSince = posting.Booked;
    }

    /// <summary>Whether it is made dormant in the close of a day.</summary>
    public bool IsDue(int day) => !IsDormant && !IsClosed && day >= UnusedSince + product.DormancyDays;

    public void IsMadeDormant() => (IsDormant, TimesMadeDormant) = (true, TimesMadeDormant + 1);

    public void IsOpenedAgain(int day) => (IsDormant, UnusedSince, TimesOpenedAgain) = (false, day, TimesOpenedAgain + 1);

    public void Closes(int day) => (IsDormant, ClosedOn) = (false, day);

    /// <summary>Whether a posting that was booked on a day counts from an earlier one.</summary>
    public bool WasBackDatedOn(int day) => Postings.Any(posting => posting.Booked == day && posting.Value < day);

    /// <summary>
    /// What has accrued up to the close of a day since the last interest payment or write-off: the interest of every day by the books of that close, less all that was
    /// paid and written off. The postings of later days are not in the books yet.
    /// </summary>
    public long Accrued(int close) => DaysUpTo(close).Sum(day => InterestOf(day, close)) - _settled;

    public IEnumerable<(AccountNumber Account, int Day, string Interest)> DaysAsTheBooksStand(int close) =>
        DaysUpTo(close).Select(day => (number, day, Text(InterestOf(day, close))));

    /// <summary>
    /// Pays on a first of a month what had accrued up to the close of the day before, when it comes to half a cent, and withholds the tax of it. Nothing is paid
    /// when the postings of the day have made the balance of a day before it lower than it was.
    /// </summary>
    /// <returns>Whether it is paid.</returns>
    public bool IsPaid(int day)
    {
        if (IsClosed)
        {
            return false;
        }

        if (DaysUpTo(day - 1).Any(past => Postings.Where(posting => posting.Booked == day && posting.Value <= past).Sum(posting => posting.Cents) < 0))
        {
            TimesPassedOver++;
            return false;
        }

        return IsPaidAll(day);
    }

    /// <summary>Pays on a day what had accrued up to the close of the day before, when it comes to half a cent, and withholds the tax of it.</summary>
    /// <returns>Whether it is paid.</returns>
    public bool IsPaidAll(int day)
    {
        var accrued = Accrued(day - 1);
        if (accrued < HalfACent)
        {
            return false;
        }

        Paid.Add((InterestFixture.Day(day), Text(accrued), Cents(accrued) / 100m));
        Postings.Add(new(null, day, day, Cents(accrued)));
        _settled += accrued;
        var (record, treatment, rate) = customer.TaxedOn(day);
        var tax = TaxOf(Cents(accrued), rate ?? 0);
        Withheld.Add((record, treatment, rate / 100m, tax / 100m));
        if (tax > 0)
        {
            Postings.Add(new(null, day, day, -tax));
        }

        return true;
    }

    /// <summary>Gives up on a day what had accrued below zero up to the close of the day before. No money moves.</summary>
    public void IsWrittenOff(int day)
    {
        var accrued = Accrued(day - 1);
        WrittenOff.Add((InterestFixture.Day(day), Text(accrued), Cents(-accrued) / 100m));
        _settled += accrued;
    }

    /// <summary>The days up to one on which it earns: from the one on which it was opened to the one before it was closed.</summary>
    private IEnumerable<int> DaysUpTo(int day)
    {
        var last = Math.Min(day, (ClosedOn - 1) ?? day);
        return last < OpenedOn ? [] : Enumerable.Range(OpenedOn, last - OpenedOn + 1);
    }

    private long InterestOf(int day, int close) => product.InterestOf(day, Postings.Where(posting => posting.Value <= day && posting.Booked <= close).Sum(posting => posting.Cents));
}
