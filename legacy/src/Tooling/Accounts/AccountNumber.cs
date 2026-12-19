namespace MyBank.Legacy.Tooling;

/// <summary>Why a text is not an account number of the legacy bank (LG2 R20 to R22).</summary>
public enum AccountNumberProblem
{
    /// <summary>The text is not of the form <c>BB-bbbb-AAAAAAA-SSS</c>.</summary>
    Form,

    /// <summary>The base is <c>0990000</c> or more, which the legacy bank never issues.</summary>
    BaseTooHigh,

    /// <summary>The digits do not pass the check of R21.</summary>
    Check,

    /// <summary>The bank number or the branch number is not the legacy bank's.</summary>
    NotLegacyBank,
}

/// <summary>What reading a text gives: an account number, or the problem and a reason for a person.</summary>
public sealed record AccountNumberReading(AccountNumber? Number, AccountNumberProblem? Problem, string? Reason);

/// <summary>
/// LG2 R20 to R23: an account number of the legacy bank, sixteen digits in four parts, written
/// <c>BB-bbbb-AAAAAAA-SSS</c>. It exists only with the legacy bank's bank and branch numbers, a base below
/// <c>0990000</c>, and digits that pass the check. It is the tooling's own, and shares no code with the bank.
/// </summary>
public sealed record AccountNumber
{
    private AccountNumber(string bank, string branch, string @base, string suffix)
    {
        Bank = bank;
        Branch = branch;
        Base = @base;
        Suffix = suffix;
    }

    /// <summary>The bank number, two digits.</summary>
    public string Bank { get; }

    /// <summary>The branch number, four digits.</summary>
    public string Branch { get; }

    /// <summary>The base, seven digits.</summary>
    public string Base { get; }

    /// <summary>The suffix, three digits.</summary>
    public string Suffix { get; }

    /// <summary>R22: the legacy bank's bank number.</summary>
    public const string LegacyBankNumber = "99";

    /// <summary>R22: the legacy bank's one branch, which stands for Fineract's one office.</summary>
    public const string LegacyBranchNumber = "0001";

    /// <summary>R21: the lowest base the legacy bank does not issue. A real bank weighs such a base otherwise.</summary>
    public const int FirstBaseNotIssued = 990000;

    /// <summary>R21: the weight of each of the sixteen digits, in their order.</summary>
    private static readonly int[] Weights = [0, 0, 6, 3, 7, 9, 0, 10, 5, 8, 4, 2, 1, 0, 0, 0];

    /// <summary>R20: the length of the text, and where its hyphens are.</summary>
    private const int TextLength = 19;

    private static readonly int[] Hyphens = [2, 7, 15];

    /// <summary>
    /// Reads the text of R20. No other spelling is read. The form is checked first, then the base (R21), then the
    /// check digits (R21), then the bank and branch numbers (R22).
    /// </summary>
    public static AccountNumberReading Read(string? text)
    {
        if (text is null || !HasForm(text))
        {
            return Refused(AccountNumberProblem.Form, "The text is not of the form BB-bbbb-AAAAAAA-SSS: sixteen digits with a hyphen after the second, the sixth and the thirteenth.");
        }

        var bank = text[..2];
        var branch = text[3..7];
        var @base = text[8..15];
        var suffix = text[16..];
        if (int.Parse(@base, System.Globalization.CultureInfo.InvariantCulture) >= FirstBaseNotIssued)
        {
            return Refused(AccountNumberProblem.BaseTooHigh, $"The base {@base} is 0990000 or more, which the legacy bank does not issue.");
        }

        if (!PassesCheck(bank + branch + @base + suffix))
        {
            return Refused(AccountNumberProblem.Check, $"{text} does not pass the check of its digits.");
        }

        if (bank != LegacyBankNumber || branch != LegacyBranchNumber)
        {
            return Refused(AccountNumberProblem.NotLegacyBank, $"{text} is not an account of the legacy bank, whose bank number is {LegacyBankNumber} and branch {LegacyBranchNumber}.");
        }

        return new AccountNumberReading(new AccountNumber(bank, branch, @base, suffix), null, null);
    }

    /// <summary>R23: the highest serial, whose base would be the last below <c>0990000</c>.</summary>
    public const int LastSerial = 98999;

    /// <summary>R23: the highest suffix.</summary>
    public const int LastSuffix = 999;

    /// <summary>
    /// R23: the account number whose base is the six digits of <paramref name="serial"/> followed by the one digit
    /// that lets it pass the check, or null when that digit would have to be ten: the caller takes the next serial.
    /// </summary>
    public static AccountNumber? Make(int serial, int suffix)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(serial);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(serial, LastSerial);
        ArgumentOutOfRangeException.ThrowIfNegative(suffix);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(suffix, LastSuffix);

        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        var start = serial.ToString("D6", invariant);
        var suffixText = suffix.ToString("D3", invariant);

        // The last digit of the base has the weight 1, so it is what the rest leaves short of a multiple of 11.
        var check = (11 - WeightedSum(LegacyBankNumber + LegacyBranchNumber + start + "0" + suffixText) % 11) % 11;
        return check == 10
            ? null
            : new AccountNumber(LegacyBankNumber, LegacyBranchNumber, start + (char)('0' + check), suffixText);
    }

    /// <summary>The text of R20.</summary>
    public override string ToString() => $"{Bank}-{Branch}-{Base}-{Suffix}";

    private static bool HasForm(string text)
    {
        if (text.Length != TextLength)
        {
            return false;
        }

        for (var index = 0; index < text.Length; index++)
        {
            var hyphen = Hyphens.Contains(index);
            if (hyphen ? text[index] != '-' : text[index] is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>R21: the sum of each digit times its weight divides by 11.</summary>
    private static bool PassesCheck(string digits) => WeightedSum(digits) % 11 == 0;

    private static int WeightedSum(string digits)
    {
        var sum = 0;
        for (var index = 0; index < digits.Length; index++)
        {
            sum += (digits[index] - '0') * Weights[index];
        }

        return sum;
    }

    private static AccountNumberReading Refused(AccountNumberProblem problem, string reason) => new(null, problem, reason);
}
