namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// New Zealand's account number rule (CL2 R10). An account number is sixteen digits, written <c>BB-bbbb-AAAAAAA-SSS</c>: the bank number,
/// the branch number, the base and the suffix. It reads the account numbers of one bank and one branch, whose base is below 0990000 and
/// whose digits pass the check: multiplied by their weights, they add up to a multiple of 11. Any suffix is good.
/// </summary>
/// <remarks>
/// A serial is the first six digits of a base. The seventh is the one that lets the number pass. For one serial in eleven it would have
/// to be ten, and the serial gives no number.
/// </remarks>
public sealed class NewZealandAccountNumberRule : IAccountNumberRule
{
    /// <summary>The rule of a bank number and a branch number, which issues from the first serial to the last.</summary>
    public NewZealandAccountNumberRule(string bankNumber, string branchNumber, int firstSerial, int lastSerial)
    {
    }

    /// <summary>
    /// The rule of the new core. No real bank has the bank number 99. The legacy bank numbers its accounts from the serial 000000 up, and
    /// has used none from 050000 up.
    /// </summary>
    public static NewZealandAccountNumberRule OfTheNewCore { get; } = new("99", "0001", 50_000, 98_999);

    public AccountNumber? Read(string? text) => throw new NotImplementedException();

    public IssuedAccountNumber Issue(int place) => throw new NotImplementedException();
}
