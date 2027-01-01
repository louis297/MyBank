namespace MyBank.Legacy.Tooling;

/// <summary>
/// MG8 R11: has Fineract put right the balances that <c>corrupt</c> wrote, before a bank is carried on. Each account with an impossible state is asked to work out
/// its interest, and with that Fineract works its balance out again from its transactions (LG6 R83). No transaction is added. Without it Fineract would refuse the
/// first hold on a balance below zero (LG6 R82), and the booking would stop there.
/// </summary>
internal static class PuttingRight
{
    private const int NotFound = 404;

    /// <summary>
    /// Asks for each account that <see cref="ImpossibleState"/> chooses as at a closed business date and that Fineract holds as active, in the order of the account
    /// numbers. One that Fineract does not hold is left to the booking, which finds that it is another bank.
    /// </summary>
    public static async Task Run(FineractClient client, BankInput input, DateOnly closed, TextWriter output)
    {
        var asked = 0;
        foreach (var number in ImpossibleState.Of(input, closed).Select(state => state.Account.Number.ToString()))
        {
            if (await Find(client, number) is not { Active: true } account)
            {
                continue;
            }

            await Requests.Write(
                client,
                HttpMethod.Post,
                $"/savingsaccounts/{account.Id}?command=calculateInterest",
                null,
                (why, inner) => new ToolingException($"Fineract did not put the balance of the account {number} right. {why}", inner));
            asked++;
        }

        await output.WriteLineAsync($"Asked Fineract to put right the balances of {asked} accounts, by working out their interest anew.");
    }

    private static async Task<ListedAccount?> Find(FineractClient client, string number)
    {
        var path = $"/savingsaccounts/external-id/{number}";
        return await client.Send(HttpMethod.Get, path) switch
        {
            Answer answer => ListedAccount.Read(answer.Body),
            Refusal { Status: NotFound } => null,
            Refusal refusal => throw new ToolingException($"Reading GET {path}: {refusal}"),
            _ => throw new InvalidOperationException(),
        };
    }
}
