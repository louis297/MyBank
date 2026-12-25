using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Store;

/// <summary>One row of <c>core.Accrual</c> (PE2 R18): the interest of one account for one business date. Written once, and never changed.</summary>
public sealed class AccrualRecord
{
    private decimal _amount;
    private decimal _balance;

    public required long AccountId { get; set; }

    /// <summary>The business date whose interest it is.</summary>
    public required BusinessDate BusinessDate { get; set; }

    /// <summary>The currency of the two amounts, which a foreign key keeps the currency of the account.</summary>
    public required Currency Currency { get; set; }

    /// <summary>The day's interest. Zero or above.</summary>
    public required UnroundedAmount Amount
    {
        get => UnroundedAmount.FromCalculation(_amount, Currency);
        set => _amount = Columns.AmountOf(value, Currency);
    }

    /// <summary>The balance that the day's interest was worked out from. It may be below zero.</summary>
    public required Money Balance
    {
        get => Money.Of(_balance, Currency);
        set => _balance = Columns.AmountOf(value, Currency);
    }

    /// <summary>The number of the rate set of the account's product that held on the date.</summary>
    public required int RateSetNumber { get; set; }
}

/// <summary>
/// One row of <c>core.AccruedInterest</c> (PE2 R19): the interest row of an account that has had an accrual. An accrual and an interest payment of the
/// account move it, and nothing removes it.
/// </summary>
public sealed class AccruedInterestRecord
{
    private decimal _amount;

    public required long AccountId { get; set; }

    /// <summary>The currency of the amount, which a foreign key keeps the currency of the account.</summary>
    public required Currency Currency { get; set; }

    /// <summary>The accrued interest.</summary>
    public required UnroundedAmount Amount
    {
        get => UnroundedAmount.FromCalculation(_amount, Currency);
        set => _amount = Columns.AmountOf(value, Currency);
    }

    /// <summary>The business date of the account's last accrual.</summary>
    public required BusinessDate AccruedThrough { get; set; }
}

/// <summary>One row of <c>core.InterestPayment</c> (PE2 R22): accrued interest that was paid into its account. Written once, and never changed.</summary>
public sealed class InterestPaymentRecord
{
    private decimal _accruedInterest;
    private decimal _amount;

    /// <summary>The id, which the database gives. It may have gaps.</summary>
    public long InterestPaymentId { get; set; }

    public required long AccountId { get; set; }

    /// <summary>The business date on which it was booked.</summary>
    public required BusinessDate BusinessDate { get; set; }

    /// <summary>The currency of the two amounts, which a foreign key keeps the currency of the account.</summary>
    public required Currency Currency { get; set; }

    /// <summary>The accrued interest that it paid. Above zero.</summary>
    public required UnroundedAmount AccruedInterest
    {
        get => UnroundedAmount.FromCalculation(_accruedInterest, Currency);
        set => _accruedInterest = Columns.AmountOf(value, Currency);
    }

    /// <summary>The money that was paid: the accrued interest, rounded. Above zero.</summary>
    public required Money Amount
    {
        get => Money.Of(_amount, Currency);
        set => _amount = Columns.AmountOf(value, Currency);
    }

    /// <summary>Its posting, by the ledger's id. No other interest payment has it.</summary>
    public required long PostingId { get; set; }

    /// <summary>Whether an operator asked for it. EOD made it when not.</summary>
    public required bool OffCycle { get; set; }

    /// <summary>The name of who asked.</summary>
    public required string PaidBy { get; set; }

    public required DateTimeOffset PaidAt { get; set; }
}

/// <summary>
/// One row of <c>core.InterestAdjustment</c> (PE6 R11): what the back-dated lines of one business date changed of the interest of one account. Written once, and
/// never changed.
/// </summary>
public sealed class InterestAdjustmentRecord
{
    private decimal _amount;

    public required long AccountId { get; set; }

    /// <summary>The business date on which the back-dated lines were booked.</summary>
    public required BusinessDate BusinessDate { get; set; }

    /// <summary>The currency of the amount, which a foreign key keeps the currency of the account.</summary>
    public required Currency Currency { get; set; }

    /// <summary>The sum of the amounts of its days. It may be below zero, and may be zero.</summary>
    public required UnroundedAmount Amount
    {
        get => UnroundedAmount.FromCalculation(_amount, Currency);
        set => _amount = Columns.AmountOf(value, Currency);
    }

    /// <summary>The earliest value date among the back-dated lines. Before the business date.</summary>
    public required BusinessDate FirstValueDate { get; set; }
}

/// <summary>One row of <c>core.InterestAdjustmentDay</c> (PE6 R11): what an interest adjustment changed of the interest of one day. Written once, and never changed.</summary>
public sealed class InterestAdjustmentDayRecord
{
    private decimal _balanceBefore;
    private decimal _balanceAfter;
    private decimal _amount;

    public required long AccountId { get; set; }

    /// <summary>The business date of its interest adjustment.</summary>
    public required BusinessDate BusinessDate { get; set; }

    /// <summary>The day, of which the account has an accrual. Before the business date.</summary>
    public required BusinessDate AccrualDate { get; set; }

    /// <summary>The currency of the three amounts, which a foreign key keeps the currency of the account.</summary>
    public required Currency Currency { get; set; }

    /// <summary>The balance as it was. It may be below zero.</summary>
    public required Money BalanceBefore
    {
        get => Money.Of(_balanceBefore, Currency);
        set => _balanceBefore = Columns.AmountOf(value, Currency);
    }

    /// <summary>The balance as it is. It may be below zero.</summary>
    public required Money BalanceAfter
    {
        get => Money.Of(_balanceAfter, Currency);
        set => _balanceAfter = Columns.AmountOf(value, Currency);
    }

    /// <summary>The number of the rate set of the account's product that held on the day.</summary>
    public required int RateSetNumber { get; set; }

    /// <summary>What the day's interest changed by. It may be below zero.</summary>
    public required UnroundedAmount Amount
    {
        get => UnroundedAmount.FromCalculation(_amount, Currency);
        set => _amount = Columns.AmountOf(value, Currency);
    }
}

/// <summary>One row of <c>core.InterestWriteOff</c> (PE6 R19): accrued interest below zero that the bank gave up. Written once, and never changed.</summary>
public sealed class InterestWriteOffRecord
{
    private decimal _accruedInterest;
    private decimal _amount;

    /// <summary>The id, which the database gives. It may have gaps.</summary>
    public long InterestWriteOffId { get; set; }

    public required long AccountId { get; set; }

    /// <summary>The business date on which it was booked.</summary>
    public required BusinessDate BusinessDate { get; set; }

    /// <summary>The currency of the two amounts, which a foreign key keeps the currency of the account.</summary>
    public required Currency Currency { get; set; }

    /// <summary>The accrued interest that it wrote off. Below zero.</summary>
    public required UnroundedAmount AccruedInterest
    {
        get => UnroundedAmount.FromCalculation(_accruedInterest, Currency);
        set => _accruedInterest = Columns.AmountOf(value, Currency);
    }

    /// <summary>The money that was booked: the accrued interest, rounded, without its sign. Above zero.</summary>
    public required Money Amount
    {
        get => Money.Of(_amount, Currency);
        set => _amount = Columns.AmountOf(value, Currency);
    }

    /// <summary>Its posting, by the ledger's id. No other write-off has it.</summary>
    public required long PostingId { get; set; }

    /// <summary>Why, in the words of who asked.</summary>
    public required string Reason { get; set; }

    /// <summary>The name of the operator who asked.</summary>
    public required string WrittenOffBy { get; set; }

    public required DateTimeOffset WrittenOffAt { get; set; }
}
