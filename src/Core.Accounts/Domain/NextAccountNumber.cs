namespace MyBank.Core.Accounts.Domain;

/// <summary>The next account number that a rule gives (CL2 R12).</summary>
/// <param name="Number">The account number.</param>
/// <param name="Taken">The count of the series after it: one past the serial that it took.</param>
public sealed record NextAccountNumber(AccountNumber Number, int Taken)
{
    /// <summary>The first account number that the rule gives from the count on, or null when it has no serial left.</summary>
    public static NextAccountNumber? From(IAccountNumberRule rule, int count)
    {
        ArgumentNullException.ThrowIfNull(rule);
        for (var place = count; ; place++)
        {
            switch (rule.Issue(place))
            {
                case IssuedAccountNumber.Issued issued:
                    return new NextAccountNumber(issued.Number, place + 1);
                case IssuedAccountNumber.NoSerialLeft:
                    return null;
            }
        }
    }
}
