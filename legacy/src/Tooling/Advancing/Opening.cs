using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG4 R1, R3 to R6: opening, one operation of the tooling. It makes Fineract ready for its first business date: it
/// reads first (R4), switches off every job that is on, whatever its name, in the order of Fineract's list, and then
/// sets the first business date on a Fineract that has none (R5). It never changes a business date Fineract has, and
/// leaves Fineract's scheduler as it is (R1).
/// </summary>
public static class Opening
{
    /// <summary>Opens Fineract and gives back how many things it changed.</summary>
    public static async Task<int> Run(FineractClient client, BankInput input, TextWriter output)
    {
        var enabled = Json.Bool(await Requests.Get(client, "/configurations/name/enable-business-date"), "enabled");
        var date = await BusinessDates.Read(client);
        var jobs = Job.List(await Requests.Get(client, "/jobs"));
        var customers = date is null ? Json.Long(await Requests.Get(client, "/clients?limit=1"), "totalFilteredRecords") : null;
        var first = input.FirstBusinessDate;
        if (enabled != true)
        {
            throw Refused("The setting enable-business-date is off. load comes first: it switches the setting on.");
        }

        if (date < first)
        {
            throw Refused(
                $"Fineract's business date, {BusinessDates.Text(date.Value)}, is before the first business date of the bank, " +
                $"{BusinessDates.Text(first)}. No bank of the tooling has one.");
        }

        if (customers > 0)
        {
            throw Refused(
                "Fineract has no business date and holds a customer: something was booked before the bank had a date. A first " +
                "business date is set on a Fineract that holds no customer: remove, start and load give one.");
        }

        var changes = 0;
        foreach (var job in jobs.Where(job => job.Active))
        {
            await Requests.Write(
                client,
                HttpMethod.Put,
                $"/jobs/short-name/{job.ShortName}",
                new JsonObject { ["active"] = false },
                (why, inner) => Stopped($"switched off the job {job.ShortName}", why, inner));
            output.WriteLine($"Switched off the job {job.ShortName}, {job.Name}.");
            changes++;
        }

        if (date is null)
        {
            await BusinessDates.Set(client, first, (why, inner) => Stopped($"set the first business date, {BusinessDates.Text(first)}", why, inner));
            output.WriteLine($"Set Fineract's business date to the first business date of the bank, {BusinessDates.Text(first)}.");
            changes++;
        }

        return changes;
    }

    /// <summary>R4: a refusal before anything is written.</summary>
    private static ToolingException Refused(string why) => new($"{why} Nothing was written.");

    /// <summary>R6: a write that was refused or failed. What was switched off stays; the next open goes on with the rest.</summary>
    private static ToolingException Stopped(string what, string why, Exception? inner) => new(
        $"open stopped while it {what}. {why}{Environment.NewLine}" +
        "What it switched off before stays. The next open looks again and goes on with the rest.",
        inner);
}
