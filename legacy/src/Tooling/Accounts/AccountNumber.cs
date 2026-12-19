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

    /// <summary>Reads the text of R20. No other spelling is read.</summary>
    public static AccountNumberReading Read(string? text) => new(null, AccountNumberProblem.Form, "Not built yet.");

    /// <summary>The text of R20.</summary>
    public override string ToString() => string.Empty;
}
