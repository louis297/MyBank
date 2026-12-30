namespace MyBank.Migration.Extract;

/// <summary>MG4 R23: an amount as text. It reads none yet.</summary>
internal sealed record Amount(string Text, bool IsZero)
{
    public static Amount? Of(string number) => number.Length == 0 ? new Amount(number, false) : null;
}
