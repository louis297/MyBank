using System.Globalization;
using MyBank.Backends.NewCore.Domain;
using MyBank.Backends.Port.Domain;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using PortAccountNumber = MyBank.Backends.Port.Domain.AccountNumber;

namespace MyBank.Backends.NewCore;

/// <summary>Makes a page of the port from the posting lines of an account (MG1 R8, R9 and R15 to R18). One page is one read of the core, which is one picture.</summary>
internal sealed class ActivityReading(AccountLinesReading lines, IAccountNumberRule rule, Action<string> error)
{
    public async Task<ActivityAnswer> After(PortAccountNumber account, LinePosition? position, CancellationToken cancellationToken)
    {
        if (rule.Read(account.Text) is not { } number
            || await lines.Read(number, position?.LineNumber ?? 0, cancellationToken) is not { } read)
        {
            return new ActivityAnswer.UnknownAccount();
        }

        var last = read.Balance.LastLineNumber;
        if (position is not null && position.LineNumber > last)
        {
            return NotOfThisCore(account, position, last);
        }

        var end = read.Lines.Count == 0 ? position : new LinePosition(read.Lines[^1].LineNumber.Value);
        var isLast = end is null || end.LineNumber == last;
        return new ActivityAnswer.Found(ActivityPage.Of([.. read.Lines.Select(LineItem.Of)], end?.ToIntakePosition(), isLast, isLast ? read.Balance.Kept : null));
    }

    /// <summary>
    /// A line number never goes away, so the feed was filled from another core than this one (R18). A person has to look: what is before the position is not read
    /// again, and the feed stays behind.
    /// </summary>
    private ActivityAnswer.Unreachable NotOfThisCore(PortAccountNumber account, LinePosition position, long last)
    {
        var reason = string.Create(
            CultureInfo.InvariantCulture, $"The intake position names the line {position.LineNumber} of the account, whose last line in the new core is {last}");
        error($"{reason}: {account.Text}. The feed was filled from another core than this one.");
        return new ActivityAnswer.Unreachable(reason);
    }
}
