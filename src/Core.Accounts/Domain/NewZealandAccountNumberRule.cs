using System.Globalization;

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
    /// <summary>A base from here up has other weights at a real bank.</summary>
    private const int BasesEndBefore = 990_000;

    private const int Divisor = 11;
    private const string SuffixOfANewAccount = "000";

    /// <summary>The form: a 0 stands for a digit.</summary>
    private const string Form = "00-0000-0000000-000";

    /// <summary>The weights of the sixteen digits, in their order. That of the last digit of the base is 1.</summary>
    private static readonly int[] Weights = [0, 0, 6, 3, 7, 9, 0, 10, 5, 8, 4, 2, 1, 0, 0, 0];

    private readonly string _start;
    private readonly int _firstSerial;
    private readonly int _lastSerial;

    /// <summary>The rule of a bank number and a branch number, which issues from the first serial to the last.</summary>
    public NewZealandAccountNumberRule(string bankNumber, string branchNumber, int firstSerial, int lastSerial)
    {
        if (!AreDigits(bankNumber, 2))
        {
            throw new ArgumentException("A bank number is two digits.", nameof(bankNumber));
        }

        if (!AreDigits(branchNumber, 4))
        {
            throw new ArgumentException("A branch number is four digits.", nameof(branchNumber));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(firstSerial);
        ArgumentOutOfRangeException.ThrowIfLessThan(lastSerial, firstSerial);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lastSerial, BasesEndBefore / 10);
        _start = $"{bankNumber}-{branchNumber}-";
        _firstSerial = firstSerial;
        _lastSerial = lastSerial;
    }

    /// <summary>
    /// The rule of the new core. No real bank has the bank number 99. The legacy bank numbers its accounts from the serial 000000 up, and
    /// has used none from 050000 up.
    /// </summary>
    public static NewZealandAccountNumberRule OfTheNewCore { get; } = new("99", "0001", 50_000, 98_999);

    public AccountNumber? Read(string? text) =>
        text is not null && HasTheForm(text) && text.StartsWith(_start, StringComparison.Ordinal) && BaseOf(text) < BasesEndBefore && Remainder(text) == 0
            ? AccountNumber.Of(text)
            : null;

    public IssuedAccountNumber Issue(int place)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(place);
        if (place > _lastSerial - _firstSerial)
        {
            return new IssuedAccountNumber.NoSerialLeft();
        }

        var lacksItsCheck = string.Create(CultureInfo.InvariantCulture, $"{_start}{_firstSerial + place:D6}");
        var check = (Divisor - Remainder($"{lacksItsCheck}0-{SuffixOfANewAccount}")) % Divisor;
        return check > 9
            ? new IssuedAccountNumber.NoneForThisSerial()
            : new IssuedAccountNumber.Issued(AccountNumber.Of(string.Create(CultureInfo.InvariantCulture, $"{lacksItsCheck}{check}-{SuffixOfANewAccount}")));
    }

    public bool IsOfItsSerials(AccountNumber number)
    {
        ArgumentNullException.ThrowIfNull(number);
        var serial = BaseOf(number.Value) / 10;
        return serial >= _firstSerial && serial <= _lastSerial;
    }

    private static bool AreDigits(string? text, int count) => text is not null && text.Length == count && text.All(char.IsAsciiDigit);

    private static bool HasTheForm(string text) =>
        text.Length == Form.Length && text.Zip(Form).All(pair => pair.Second == '0' ? char.IsAsciiDigit(pair.First) : pair.First == pair.Second);

    private int BaseOf(string text) => int.Parse(text.AsSpan(_start.Length, 7), NumberStyles.None, CultureInfo.InvariantCulture);

    /// <summary>What is left when the weighted sum of the sixteen digits is divided.</summary>
    private static int Remainder(string text) => text.Where(char.IsAsciiDigit).Zip(Weights, (digit, weight) => (digit - '0') * weight).Sum() % Divisor;
}
