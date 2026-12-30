using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// MG6 R27 to R29: <c>corrupt</c>. It writes the impossible states of a bank with dirty data, as at the business date
/// that Fineract closed last, each by one statement that <c>psql</c> runs inside the database server's container. This
/// is the one place in the repository that writes to Fineract's database, and it writes one column of one table.
/// </summary>
public static class Corrupt
{
    /// <summary>Writes each balance that is not yet as planned, and gives back how many it wrote.</summary>
    internal static async Task<int> Run(FineractClient client, Compose compose, BankInput input, TextWriter output)
    {
        if (!input.DirtyData)
        {
            throw Refused("The bank has no dirty data, so it has no impossible state. corrupt migration names the migration bank.");
        }

        if (await BusinessDates.ReadClosed(client) is not { } date)
        {
            throw Refused("Fineract has no closed business date. corrupt writes the impossible states as at the business date that was closed last.");
        }

        if (date < input.FirstBusinessDate)
        {
            throw Refused($"The business date that Fineract closed last, {BusinessDates.Text(date)}, is before the first of the bank, {BusinessDates.Text(input.FirstBusinessDate)}.");
        }

        var plans = Generator.Plans(input).TakeWhile(plan => plan.Date <= date).ToList();
        if (await Booking.LastStepNotBooked(client, plans) is { } last)
        {
            throw Refused($"The business date {BusinessDates.Text(last.Date)} was not booked for this bank: Fineract does not hold its last step, {last.Step.Line}.");
        }

        var written = 0;
        foreach (var state in ImpossibleState.Of(input, plans))
        {
            var number = state.Account.Number.ToString();
            var account = await Requests.Get(client, $"/savingsaccounts/external-id/{number}");
            var balance = Json.Decimal(Json.Property(account, "summary"), "accountBalance")
                ?? throw Stopped(number, "Fineract's answer gives no balance.");
            if (IsAsPlanned(state, balance))
            {
                continue;
            }

            await Write(compose, state, number);
            await output.WriteLineAsync(state.Record.Line);
            written++;
        }

        return written;
    }

    /// <summary>R27: a balance below zero is the amount itself, and one with a fraction is any balance that has it.</summary>
    private static bool IsAsPlanned(ImpossibleState state, decimal balance) => state.Kind == DirtyKind.BelowZero
        ? balance == state.Value
        : balance - Math.Round(balance, state.Account.Currency.DecimalPlaces, MidpointRounding.ToZero) == state.Value;

    /// <summary>
    /// R28: the statement for a state. It holds an account number, which has digits and hyphens only, and an amount
    /// written from a decimal. A fraction is added to the balance cut to its currency's decimal places, so that a second
    /// run gives the same.
    /// </summary>
    private static string Statement(ImpossibleState state, string number)
    {
        var balance = state.Kind == DirtyKind.BelowZero
            ? state.Text
            : $"trunc(account_balance_derived, {state.Account.Currency.DecimalPlaces.ToString(CultureInfo.InvariantCulture)}) + {state.Text}";
        return $"UPDATE m_savings_account SET account_balance_derived = {balance} WHERE external_id = '{number}';";
    }

    /// <summary>Runs one statement. It must change one row, and no other number.</summary>
    private static async Task Write(Compose compose, ImpossibleState state, string number)
    {
        const string OneRow = "UPDATE 1";
        var result = await compose.Run(LegacyBank.Exec(
            "psql", "-U", LegacyBank.Role, "-d", LegacyBank.BankDatabase, "-v", "ON_ERROR_STOP=1", "-c", Statement(state, number)));
        if (!result.Succeeded)
        {
            throw Stopped(number, $"psql failed. Compose wrote: {result.Error.Trim()}");
        }

        if (result.OutputText.Trim() is var answer && answer != OneRow)
        {
            throw Stopped(number, $"psql answered {answer}, and not {OneRow}.");
        }
    }

    private static ToolingException Refused(string why) => new($"{why} Nothing was written.");

    private static ToolingException Stopped(string number, string why) => new(
        $"corrupt stopped at the account {number}. {why}{Environment.NewLine}What it wrote before stays. The next corrupt goes on with the rest.");
}
