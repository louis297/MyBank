using System.Security.Cryptography;
using MyBank.Core.Accounts.Domain;
using MyBank.Migration.Domain;
using MyBank.Migration.Packages;
using MyBank.Primitives;

namespace MyBank.Migration.Comparing;

/// <summary>
/// MG8 R23: the one reader of the legacy figures: a heading, and then a line for each account, with the members of their tables in their order. It is written from those
/// tables, and shares no code with the legacy side, which writes the file.
/// </summary>
internal sealed class LegacyFiguresReading(IAccountNumberRule accountNumbers)
{
    private const int Form = 1;

    /// <summary>Reads the file whole. Throws <see cref="RunRefused"/> at the first thing that is not as the form says.</summary>
    public async Task<LegacyFigures> Read(string file, CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(file))
            {
                throw new RunRefused($"There is no file {file}.");
            }

            var (name, bytes) = (Path.GetFileName(file), await File.ReadAllBytesAsync(file, cancellationToken));
            var lines = TextLines.Of(name, bytes);
            if (lines.Count == 0)
            {
                throw new Place(name, 1).Refused("it is not there, and has to be the heading.");
            }

            var (since, asAt) = Members.OfLine(lines[0], Heading);
            var accounts = new Dictionary<AccountNumber, LegacyAccount>();
            foreach (var line in lines.Skip(1))
            {
                var (number, account) = Members.OfLine(line, members => Account(members, since, asAt));
                if (!accounts.TryAdd(number, account))
                {
                    throw line.At.Refused("accountNumber", "a line before it is of the same account.");
                }
            }

            return new LegacyFigures(Convert.ToHexStringLower(SHA256.HashData(bytes)), since, asAt, accounts);
        }
        catch (Exception refused) when (refused is RunRefused or PackageRefused)
        {
            throw new RunRefused($"The legacy figures are refused. {refused.Message}");
        }
    }

    private static (BusinessDate Since, BusinessDate AsAt) Heading(Members members)
    {
        if (members.Count("form") != Form)
        {
            throw members.Refused("form", "this build reads legacy figures of another form. Make them anew, from the extract.");
        }

        var (since, asAt) = (BusinessDate.FromDateOnly(members.Day("since")), BusinessDate.FromDateOnly(members.Day("asAt")));
        members.Sha256("extract");
        return (since, asAt);
    }

    // The members are read in the order of their table, which is the order in which they stand here.
    private (AccountNumber Number, LegacyAccount Account) Account(Members members, BusinessDate since, BusinessDate asAt)
    {
        var number = accountNumbers.Read(members.Text("accountNumber")) ?? throw members.Refused("accountNumber", "the account number rule reads no account number.");
        var currency = Currency.TryFromCode(members.Text("currency"), out var its) ? its : throw members.Refused("currency", "it is no currency that the bank knows.");
        var state = members.Word("state", "open", "closed", "notOpened") switch
        {
            "open" => LegacyState.Open,
            "closed" => LegacyState.Closed,
            _ => LegacyState.NotOpened,
        };
        var (balance, onHold, before) = (members.Amount("balance"), members.Amount("onHold"), members.Amount("taxWithheldBefore"));
        var payments = members.Array("payments", payment => new PaymentOnADate(BusinessDate.FromDateOnly(payment.Day("date")), payment.Amount("interest"), payment.Amount("tax")));
        if (payments.Any(payment => payment.Date <= since || payment.Date > asAt))
        {
            throw members.Refused("payments", "one is on no date of the run.");
        }

        if (payments.Zip(payments.Skip(1)).Any(two => two.First.Date >= two.Second.Date))
        {
            throw members.Refused("payments", "they are not in the order of their dates, each once.");
        }

        return (number, new LegacyAccount(currency, new LegacySide(state, balance, onHold, before, payments)));
    }
}
