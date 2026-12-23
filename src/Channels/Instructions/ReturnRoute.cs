using Microsoft.Extensions.DependencyInjection;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Feeds;
using MyBank.Channels.Frame;
using MyBank.Payments;
using MyBank.Payments.Domain;

namespace MyBank.Channels.Instructions;

/// <summary>
/// The return route (CH6 R2 and R8 to R12): POST /v1/accounts/{accountNumber}/return-instructions, the operation
/// sendReturnInstruction. It looks at the form of the instruction before anything is read, then at the account, then finds the
/// entry that the instruction names, and hands the instruction to the payments module with the booking reference of the entry.
/// Whether that entry can be sent back is the payments module's to say. The channel layer keeps nothing of the instruction.
/// </summary>
public static class ReturnRoute
{
    private const string InstructionId = "instructionId";
    private const string ReturnOf = "returnOf";

    public static ContractRoute SendReturnInstruction { get; } = new("POST", "/v1/accounts/{accountNumber}/return-instructions", [], Answer)
    {
        Body = [BodyField.Text(InstructionId), BodyField.Text(ReturnOf)],
    };

    private static async Task<ContractAnswer> Answer(ContractRequest request, CancellationToken cancellationToken)
    {
        if (Problem(request, out var instruction) is { } problem)
        {
            return InstructionAnswers.Invalid(problem);
        }

        var accounts = request.Services.GetRequiredService<AccountReading>();
        if (await accounts.CurrencyOf(request.CorporateCustomerId, instruction!.Account, cancellationToken) is null)
        {
            return new ContractAnswer.Error(ErrorKind.UnknownAccount);
        }

        var booking = await accounts.BookingOf(instruction.Account, instruction.ReturnOf, cancellationToken);
        return InstructionAnswers.Of(await request.Services.GetRequiredService<IReturnTaking>().Take(instruction, booking, cancellationToken));
    }

    /// <summary>What is wrong with the form of the instruction (R8), or null and the instruction. It says nothing of the account or of the entry.</summary>
    private static string? Problem(ContractRequest request, out ReturnInstruction? instruction)
    {
        instruction = null;
        if (!AccountNumber.TryOf(request.Values["accountNumber"], out var account))
        {
            return InstructionAnswers.NoAccountNumber;
        }

        foreach (var field in new[] { InstructionId, ReturnOf })
        {
            if (!ContractText.IsId(request.Body[field]))
            {
                return InstructionAnswers.NoId(field);
            }
        }

        instruction = new ReturnInstruction(request.CorporateCustomerId, request.Body[InstructionId], account, request.Body[ReturnOf]);
        return null;
    }
}
