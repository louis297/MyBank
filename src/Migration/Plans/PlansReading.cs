using System.Globalization;
using MyBank.Core.Accounts.Domain;
using MyBank.Migration.Domain;
using MyBank.Migration.Packages;
using MyBank.Primitives;

namespace MyBank.Migration.Plans;

/// <summary>
/// MG8 R16: the one reader of the plans of a parallel run: a folder that holds one file <c>yyyy-MM-dd.txt</c> for each date from the day after <c>asAt</c> to a last
/// one, and nothing else.
/// </summary>
internal sealed class PlansReading(IAccountNumberRule accountNumbers)
{
    /// <summary>Reads the plans whole. Throws <see cref="RunRefused"/> at the first thing that is not as R9 and R16 say.</summary>
    /// <param name="folder">The folder of the plans.</param>
    /// <param name="asAt">The day that the package is as at.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    public async Task<PlansOfARun> Read(string folder, BusinessDate asAt, CancellationToken cancellationToken)
    {
        try
        {
            var dates = DatesOfARun.Of(asAt, LastOf(folder, asAt));
            var steps = new List<Step>();
            for (var date = dates.First; date <= dates.Last; date = date.AddDays(1))
            {
                var file = FileOf(date);
                steps.AddRange(TextLines.Of(file, await File.ReadAllBytesAsync(Path.Combine(folder, file), cancellationToken)).Select(line => StepOf(line, date)));
            }

            return new PlansOfARun(dates, steps);
        }
        catch (Exception refused) when (refused is RunRefused or PackageRefused)
        {
            throw new RunRefused($"The plans are refused. {refused.Message}");
        }
    }

    /// <summary>The last date of the plans, once the folder is seen to hold one file for each date up to it and nothing else.</summary>
    private static BusinessDate LastOf(string folder, BusinessDate asAt)
    {
        if (!Directory.Exists(folder))
        {
            throw new RunRefused($"There is no folder {folder}.");
        }

        var names = Directory.EnumerateFileSystemEntries(folder).Select(entry => Path.GetFileName(entry)!).Order(StringComparer.Ordinal).ToList();
        var last = asAt.AddDays(names.Count);
        for (var date = asAt.AddDays(1); date <= last; date = date.AddDays(1))
        {
            // The names of dates stand in the order of the dates, so the first that is not the next date's is left over, or stands where one is missing.
            var (name, expected) = (names[date.ToDateOnly().DayNumber - asAt.ToDateOnly().DayNumber - 1], FileOf(date));
            if (name != expected)
            {
                throw new RunRefused(IsOfADateAfter(name, date) ? $"{expected} is not there. Each date of a run has its plan, from the day after {asAt} on." : $"{name} lies in the folder, and is the plan of no date of a run that begins on {asAt.AddDays(1)}.");
            }

            if (!File.Exists(Path.Combine(folder, name)))
            {
                throw new RunRefused($"{name} is no file.");
            }
        }

        return names.Count > 0 ? last : throw new RunRefused($"{FileOf(last.AddDays(1))} is not there, nor any other plan.");
    }

    private static bool IsOfADateAfter(string name, BusinessDate date) =>
        DateOnly.TryParseExact(name, "yyyy-MM-dd'.txt'", CultureInfo.InvariantCulture, DateTimeStyles.None, out var its) && BusinessDate.FromDateOnly(its) > date;

    private static string FileOf(BusinessDate date) => $"{date}.txt";

    /// <summary>The step of a line, which has to be that of its place in its plan: the reference of a step is its date and its number (LG3 R17).</summary>
    private Step StepOf(TextLine line, BusinessDate date)
    {
        var step = StepLine.Read(line.Text, accountNumbers) ?? throw line.At.Refused("it is in no form of a step of a plan.");
        return step.BookedOn == date && step.Reference.Number == line.At.Line ? step : throw line.At.Refused("its generator reference is not that of the line.");
    }
}
