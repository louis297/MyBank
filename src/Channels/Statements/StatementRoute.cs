namespace MyBank.Channels.Statements;

/// <summary>
/// The statement route (CH8 R2 and R23): GET /v1/accounts/{accountNumber}/statements/{statementDate}, the operation
/// getStatement. It looks at the form of the request before anything is read, and leaves the rest to the use case.
/// </summary>
public static class StatementRoute
{
    public static ContractRoute GetStatement { get; } = new("GET", "/v1/accounts/{accountNumber}/statements/{statementDate}", [], Answer);

    private static Task<ContractAnswer> Answer(ContractRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();
}
