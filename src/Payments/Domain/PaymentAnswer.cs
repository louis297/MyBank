namespace MyBank.Payments.Domain;

/// <summary>The one answer of an instruction (CH4 R4): accepted, or rejected with a reason.</summary>
public abstract record PaymentAnswer
{
    private PaymentAnswer()
    {
    }

    /// <summary>The bank holds the debit, and stands for the payment.</summary>
    public sealed record Accepted : PaymentAnswer;

    /// <summary>The bank will never make the payment.</summary>
    /// <param name="Reason">A code of ISO 20022's external code set for status reasons (R5).</param>
    public sealed record Rejected(string Reason) : PaymentAnswer;
}
