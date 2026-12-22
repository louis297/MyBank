using Microsoft.Extensions.DependencyInjection;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Feeds;
using MyBank.Channels.Frame;
using MyBank.Payments;
using MyBank.Payments.Domain;
using MyBank.Primitives;

namespace MyBank.Channels.Instructions;

/// <summary>
/// The payment route (CH4 R2 and R11 to R13): POST /v1/accounts/{accountNumber}/payment-instructions, the operation
/// sendPaymentInstruction. It looks at the form of the instruction before anything is read, then at the account and its
/// currency, and hands the instruction to the payments module. The channel layer keeps nothing of it.
/// </summary>
public static class PaymentRoute
{
    private const string InstructionId = "instructionId";
    private const string Amount = "amount.amount";
    private const string CurrencyCode = "amount.currency";
    private const string PayeeName = "payee.name";
    private const string PayeeAccount = "payee.account";
    private const string Reference = "reference";

    public static ContractRoute SendPaymentInstruction { get; } = new("POST", "/v1/accounts/{accountNumber}/payment-instructions", [], Answer)
    {
        Body =
        [
            BodyField.Text("instructionId"),
            BodyField.Object("amount", BodyField.Text("amount"), BodyField.Text("currency")),
            BodyField.Object("payee", BodyField.Text("name"), BodyField.Text("account")),
            BodyField.OptionalText("reference"),
        ],
    };

    private static async Task<ContractAnswer> Answer(ContractRequest request, CancellationToken cancellationToken)
    {
        if (Problem(request, out var instruction) is { } problem)
        {
            return Invalid(problem);
        }

        var currency = await request.Services.GetRequiredService<AccountReading>().CurrencyOf(request.CredentialName, instruction!.Account, cancellationToken);
        if (currency is null)
        {
            return new ContractAnswer.Error(ErrorKind.UnknownAccount);
        }

        if (currency != instruction.Amount.Currency)
        {
            return Invalid($"The field '{CurrencyCode}' is not the currency of the account.");
        }

        return await request.Services.GetRequiredService<InstructionTaking>().Take(instruction, cancellationToken) switch
        {
            TakingOutcome.Answered answered => new ContractAnswer.Result(PaymentAnswerBody.Of(answered)),
            TakingOutcome.UsedWithOtherContent => new ContractAnswer.Error(ErrorKind.InstructionIdReused),
            TakingOutcome.TryAgainLater => new ContractAnswer.Error(ErrorKind.Unavailable),
            var outcome => throw new InvalidOperationException($"The instruction was answered with {outcome.GetType().Name}."),
        };
    }

    /// <summary>What is wrong with the form of the instruction (R11), or null and the instruction. It says nothing of the account.</summary>
    private static string? Problem(ContractRequest request, out PaymentInstruction? instruction)
    {
        instruction = null;
        var body = request.Body;
        if (!AccountNumber.TryOf(request.Values["accountNumber"], out var account))
        {
            return "The path parameter 'accountNumber' is no account number: it is written BB-bbbb-AAAAAAA-SSS, in digits.";
        }

        if (!ContractText.IsId(body[InstructionId]))
        {
            return $"The field '{InstructionId}' is no id: it is 1 to 35 characters, each a letter, a digit or a hyphen.";
        }

        if (!Currency.TryFromCode(body[CurrencyCode], out var currency))
        {
            return $"The field '{CurrencyCode}' is no currency that the bank has.";
        }

        if (!Money.TryRead(body[Amount], currency, out var amount) || amount <= Money.Zero(currency))
        {
            return $"The field '{Amount}' is no amount above zero in {currency.Code}, with at most {currency.DecimalPlaces} decimal places.";
        }

        foreach (var (field, longest) in new[] { (PayeeName, 140), (PayeeAccount, 34), (Reference, 140) })
        {
            if (body.TryGetValue(field, out var text) && !ContractText.IsText(text, longest))
            {
                return $"The field '{field}' is no text of 1 to {longest} characters on one line.";
            }
        }

        instruction = new PaymentInstruction(
            request.CredentialName, body[InstructionId], account, amount, new Payee(body[PayeeName], body[PayeeAccount]), body.GetValueOrDefault(Reference));
        return null;
    }

    private static ContractAnswer.Error Invalid(string detail) => new(ErrorKind.InvalidRequest, detail);
}
