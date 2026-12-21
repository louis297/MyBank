using MyBank.Primitives;

namespace MyBank.Backends.Port.Domain;

/// <summary>The answer to a read of the backend's business date (CH2 R24 and R25): the date, or unreachable.</summary>
public abstract record BusinessDateAnswer
{
    private BusinessDateAnswer()
    {
    }

    public sealed record Found(BusinessDate Date) : BusinessDateAnswer;

    public sealed record Unreachable(string Reason) : BusinessDateAnswer;
}
