using MyBank.Channels.Frame;
using MyBank.Payments;

namespace MyBank.Channels.Instructions;

/// <summary>What the payment route and the return route answer in the same words (CH4 R11 and R13, CH6 R8 and R11).</summary>
internal static class InstructionAnswers
{
    public const string NoAccountNumber = "The path parameter 'accountNumber' is no account number: it is written BB-bbbb-AAAAAAA-SSS, in digits.";

    public static string NoId(string field) => $"The field '{field}' is no id: it is 1 to 35 characters, each a letter, a digit or a hyphen.";

    public static ContractAnswer.Error Invalid(string detail) => new(ErrorKind.InvalidRequest, detail);

    /// <summary>What a client is told of what the payments module gave back.</summary>
    public static ContractAnswer Of(TakingOutcome outcome) => outcome switch
    {
        TakingOutcome.Answered answered => new ContractAnswer.Result(PaymentAnswerBody.Of(answered)),
        TakingOutcome.UsedWithOtherContent => new ContractAnswer.Error(ErrorKind.InstructionIdReused),
        TakingOutcome.TryAgainLater => new ContractAnswer.Error(ErrorKind.Unavailable),
        _ => throw new InvalidOperationException($"The instruction was answered with {outcome.GetType().Name}."),
    };
}
