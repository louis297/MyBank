using System.Globalization;
using MyBank.Core.Accounts.Domain;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>
/// An account number rule of another form (CL2 R9), which shows that nothing but the rule knows the form: an account number is <c>T</c> and
/// eight digits. The serial at the place 1 gives none. It issues none from <c>T50000000</c> up.
/// </summary>
public sealed class AnotherRule : IAccountNumberRule
{
    public AccountNumber? Read(string? text) => text is ['T', .. { Length: 8 } digits] && digits.All(char.IsAsciiDigit) ? AccountNumber.Of(text) : null;

    public IssuedAccountNumber Issue(int place) => place switch
    {
        1 => new IssuedAccountNumber.NoneForThisSerial(),
        >= 49_999_999 => new IssuedAccountNumber.NoSerialLeft(),
        _ => new IssuedAccountNumber.Issued(AccountNumber.Of(string.Create(CultureInfo.InvariantCulture, $"T{place + 1:D8}"))),
    };

    public bool IsOfItsSerials(AccountNumber number) => string.CompareOrdinal(number.Value, "T50000000") < 0;
}
