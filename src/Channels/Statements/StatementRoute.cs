using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Frame;
using MyBank.Primitives;

namespace MyBank.Channels.Statements;

/// <summary>
/// The statement route (CH8 R2 and R23): GET /v1/accounts/{accountNumber}/statements/{statementDate}, the operation
/// getStatement. It looks at the form of the request before anything is read, and leaves the rest to the use case.
/// </summary>
public static partial class StatementRoute
{
    public static ContractRoute GetStatement { get; } = new("GET", "/v1/accounts/{accountNumber}/statements/{statementDate}", [], Answer);

    private static async Task<ContractAnswer> Answer(ContractRequest request, CancellationToken cancellationToken)
    {
        if (!AccountNumber.TryOf(request.Values["accountNumber"], out var account))
        {
            return Invalid("The path parameter 'accountNumber' is no account number: it is written BB-bbbb-AAAAAAA-SSS, in digits.");
        }

        if (!TryDate(request.Values["statementDate"], out var date))
        {
            return Invalid("The path parameter 'statementDate' is no business date: it is a date of the calendar, written YYYY-MM-DD, in digits.");
        }

        var outcome = await request.Services.GetRequiredService<StatementReading>().Read(request.CorporateCustomerId, account, date.Value, cancellationToken);
        return outcome switch
        {
            ReadStatementOutcome.Ended ended => new ContractAnswer.Document(StatementDocument.MediaType, StatementDocument.Write(ended.Of)),
            ReadStatementOutcome.UnknownAccount => new ContractAnswer.Error(ErrorKind.UnknownAccount),
            ReadStatementOutcome.UnknownStatement => new ContractAnswer.Error(ErrorKind.UnknownStatement),
            ReadStatementOutcome.NotReady => new ContractAnswer.Error(ErrorKind.StatementNotReady),
            ReadStatementOutcome.Stopped => new ContractAnswer.Error(ErrorKind.FeedStopped),
            _ => throw new InvalidOperationException($"The statement was answered with {outcome.GetType().Name}."),
        };
    }

    private static ContractAnswer.Error Invalid(string detail) => new(ErrorKind.InvalidRequest, detail);

    private static bool TryDate(string text, [NotNullWhen(true)] out BusinessDate? date)
    {
        date = null;
        return DateForm().Match(text) is { Success: true } form
            && BusinessDate.TryOf(Number(form.Groups[1]), Number(form.Groups[2]), Number(form.Groups[3]), out date);
    }

    private static int Number(Group digits) => int.Parse(digits.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\A([0-9]{4})-([0-9]{2})-([0-9]{2})\z")]
    private static partial Regex DateForm();
}
