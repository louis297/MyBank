using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Channels.Domain;

/// <summary>What stands in the way of a carry-over (CO2 R8 to R10), each with a word of its own.</summary>
public enum CarryOverReason
{
    /// <summary>The bank is held at a jump of the business date.</summary>
    Held,

    /// <summary>The payments module has waiting work.</summary>
    WaitingWork,

    /// <summary>The port gave no business date, or answered unreachable for a page of the account.</summary>
    BackendUnreachable,

    /// <summary>The business date of the backend that the feeds go on in is not the latest accepted one, or there is none.</summary>
    BusinessDateDiffers,

    /// <summary>A feed, or the bank, was not at the write what it was when it was read.</summary>
    MovedMeanwhile,

    /// <summary>The feed left the backend that it is to go on in, by a carry-over before. None is undone: the way back is a restore.</summary>
    LeftBefore,

    /// <summary>The feed is stopped.</summary>
    Stopped,

    /// <summary>The feed has no check, or its latest one did not agree or is not at its last entry.</summary>
    NotChecked,

    /// <summary>The feed's latest check was not made with the latest accepted business date.</summary>
    CheckedOnAnotherDate,

    /// <summary>The backend that the feed goes on in does not have the account.</summary>
    UnknownAccount,

    /// <summary>The balance there is in another currency than the feed's.</summary>
    CurrencyDiffers,

    /// <summary>The balance there is not the feed's last statement balance. There is no tolerance.</summary>
    BalanceDiffers,
}

/// <summary>The words of the reasons, as an operator reads them in an answer and in the log.</summary>
public static class CarryOverReasons
{
    /// <summary>The name of the reason, with a small first letter.</summary>
    public static string Word(this CarryOverReason reason)
    {
        var name = reason.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}

/// <summary>The feed's latest backend balance check: where in the feed it was made, its two balances, and the business date that it was made with, or none.</summary>
public sealed record LatestCheck(long SequenceNumber, Money StatementBalance, Money BackendBalance, BusinessDate? BusinessDate);

/// <summary>A feed in the backend that it leaves (CO2 R9): all of it is read from the store.</summary>
/// <param name="LeftBefore">Whether a carry-over before took the feed out of the backend that it is to go on in (R6).</param>
/// <param name="Stopped">Whether the feed is stopped.</param>
/// <param name="LastSequenceNumber">The sequence number of its last entry, or zero.</param>
/// <param name="Check">Its latest check, or null when it has none.</param>
public sealed record LeavingFeed(bool LeftBefore, bool Stopped, long LastSequenceNumber, LatestCheck? Check)
{
    /// <summary>The first thing that keeps the feed from leaving, or null when it is ready to leave.</summary>
    /// <param name="accepted">The latest accepted business date, or null when there is none.</param>
    public CarryOverReason? Reason(BusinessDate? accepted) =>
        LeftBefore ? CarryOverReason.LeftBefore
        : Stopped ? CarryOverReason.Stopped
        : Check is null || Check.SequenceNumber != LastSequenceNumber || BalanceCheck.Compare(Check.StatementBalance, Check.BackendBalance) != CheckResult.Agreed ? CarryOverReason.NotChecked
        : Check.BusinessDate is null || Check.BusinessDate != accepted ? CarryOverReason.CheckedOnAnotherDate
        : null;
}

/// <summary>What the backend that a feed goes on in says of its account, page by page (CO2 R10). It looks at no item, and reads no position.</summary>
public abstract record Arrival
{
    private Arrival()
    {
    }

    /// <summary>The page was not the last: the next is the one after this position.</summary>
    public sealed record ReadOn(IntakePosition After) : Arrival;

    /// <summary>The feed can go on, after this position, or from the account's first activity when it has none. The balance is the feed's.</summary>
    public sealed record GoesOn(IntakePosition? Position, Money Balance) : Arrival;

    /// <summary>The feed cannot go on. The balance that the backend gave, when it gave one.</summary>
    public sealed record CannotGoOn(CarryOverReason Reason, Money? Balance) : Arrival;

    /// <summary>
    /// What an answer of the port says of the feed. Throws for a page that is not the last and has the position that was asked after: that is a fault of the
    /// adapter (CH2 R18), and a read that went on from it would never end.
    /// </summary>
    /// <param name="lastStatementBalance">The feed's last statement balance, in its currency.</param>
    /// <param name="asked">The position that the page was asked after, or null for the first.</param>
    /// <param name="answer">What the port answered.</param>
    public static Arrival Of(Money lastStatementBalance, IntakePosition? asked, ActivityAnswer answer) => answer switch
    {
        ActivityAnswer.UnknownAccount => new CannotGoOn(CarryOverReason.UnknownAccount, null),
        ActivityAnswer.Unreachable => new CannotGoOn(CarryOverReason.BackendUnreachable, null),
        ActivityAnswer.Found { Page: { IsLast: true } page } => AtTheEnd(lastStatementBalance, page.Position, page.Balance!),
        ActivityAnswer.Found { Page.Position: { } position } when position != asked => new ReadOn(position),
        ActivityAnswer.Found => throw new InvalidOperationException("The port gave a page that is not the last, and whose position is the one that it was asked after."),
        _ => throw new InvalidOperationException($"The port gave an answer of the kind {answer.GetType().Name}."),
    };

    private static Arrival AtTheEnd(Money lastStatementBalance, IntakePosition? position, Money balance) => BalanceCheck.Compare(lastStatementBalance, balance) switch
    {
        CheckResult.Agreed => new GoesOn(position, balance),
        CheckResult.Differs => new CannotGoOn(CarryOverReason.BalanceDiffers, balance),
        _ => new CannotGoOn(CarryOverReason.CurrencyDiffers, balance),
    };
}

/// <summary>How much waiting work the payments module has, by kind (CH7 R30).</summary>
public sealed record WaitingNumbers(int Instructions, int Recalls, int ClearingBookings)
{
    /// <summary>Whether there is any.</summary>
    public bool Any => Instructions > 0 || Recalls > 0 || ClearingBookings > 0;
}

/// <summary>What has to be true of the bank (CO2 R8).</summary>
public static class BankReasons
{
    /// <summary>Everything that stands in the way of the bank, in the order of the spec's table.</summary>
    /// <param name="held">Whether the bank is held at a jump of the business date.</param>
    /// <param name="waiting">The waiting work.</param>
    /// <param name="given">What the backend that the feeds go on in answered for its business date, or null when it was not asked.</param>
    /// <param name="accepted">The latest accepted business date, or null when there is none.</param>
    public static IReadOnlyList<CarryOverReason> Of(bool held, WaitingNumbers waiting, BusinessDateAnswer? given, BusinessDate? accepted)
    {
        var reasons = new List<CarryOverReason>();
        if (held)
        {
            reasons.Add(CarryOverReason.Held);
        }

        if (waiting.Any)
        {
            reasons.Add(CarryOverReason.WaitingWork);
        }

        if (given is BusinessDateAnswer.Unreachable)
        {
            reasons.Add(CarryOverReason.BackendUnreachable);
        }

        if (given is BusinessDateAnswer.Found found && found.Date != accepted)
        {
            reasons.Add(CarryOverReason.BusinessDateDiffers);
        }

        return reasons;
    }
}

/// <summary>One feed of a carry-over, and what was found of it (CO2 R9 and R10).</summary>
/// <param name="LastSequenceNumber">The feed's last sequence number.</param>
/// <param name="LastStatementBalance">Its last statement balance, in its currency.</param>
/// <param name="BackendBalance">The balance that the backend gave that it goes on in, or null when it gave none, or was not asked.</param>
/// <param name="PositionGiven">The intake position that the feed is given, or null when it is none, or when it cannot go on.</param>
/// <param name="Reasons">What keeps it from leaving, and what keeps it from going on.</param>
public sealed record CarryOverFeed(
    int FeedId, string AccountNumber, long LastSequenceNumber, Money LastStatementBalance, Money? BackendBalance, IntakePosition? PositionGiven, IReadOnlyList<CarryOverReason> Reasons);

/// <summary>A carry-over as it was found (CO2 R8 to R11).</summary>
/// <param name="ArrivingSideChecked">Whether the backend that the feeds go on in was asked: only a host whose backend it is can.</param>
/// <param name="Accepted">The latest accepted business date, or null.</param>
/// <param name="BackendDate">The business date that the backend gave that the feeds go on in, or null.</param>
/// <param name="Reasons">What stands in the way of the bank.</param>
/// <param name="Feeds">The feeds, by their numbers.</param>
public sealed record CarryOver(
    bool ArrivingSideChecked,
    BusinessDate? Accepted,
    BusinessDate? BackendDate,
    WaitingNumbers Waiting,
    IReadOnlyList<CarryOverReason> Reasons,
    IReadOnlyList<CarryOverFeed> Feeds)
{
    /// <summary>Whether nothing stands in the way, of the bank or of any feed.</summary>
    public bool IsReady => Reasons.Count == 0 && Feeds.All(feed => feed.Reasons.Count == 0);
}
