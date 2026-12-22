using System.Globalization;
using System.Text.Json;
using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract;

/// <summary>What the adapter reads of a savings account (CH9 R12).</summary>
internal sealed record FineractAccount(long Id, long ProductId, Money Balance);

/// <summary>One entry of an account's journal: its id, and the entry as Fineract gave it.</summary>
internal sealed record JournalEntry(long Id, JsonElement Json);

/// <summary>
/// The reads of an account and of its journal (CH9 R12 to R14 and R21). Each throws
/// <see cref="UnreachableException"/> when Fineract gave no answer that can be used.
/// </summary>
internal sealed class FineractReads(FineractClient client)
{
    private const string NoSuchThing = "error.msg.resource.not.found";

    /// <summary>The answer to a read whose refusal has no meaning of its own: any refusal is unreachable (R24).</summary>
    public async Task<FineractResponse.Answer> Answer(string path, string query, CancellationToken cancellationToken) =>
        await client.Get(path, query, cancellationToken) switch
        {
            FineractResponse.Answer answer => answer,
            FineractResponse.Refusal refusal => throw refusal.Unreachable(),
            var other => throw new InvalidOperationException($"The client gave a response of the kind {other.GetType().Name}."),
        };

    /// <summary>The account with this number, which Fineract holds as its external id, or null when there is none (R12).</summary>
    public async Task<FineractAccount?> Account(AccountNumber number, CancellationToken cancellationToken)
    {
        var response = await client.Get("/savingsaccounts/external-id/" + number.Text, string.Empty, cancellationToken);
        if (response is FineractResponse.Refusal refusal)
        {
            return refusal.Code == NoSuchThing ? null : throw refusal.Unreachable();
        }

        var answer = (FineractResponse.Answer)response;
        if (Wire.Id(answer.Body, "id") is not { } id || Wire.Id(answer.Body, "savingsProductId") is not { } product)
        {
            throw answer.Unusable("the account has no id, or no product");
        }

        if (!Currency.TryFromCode(Wire.Text(answer.Body, "currency", "code"), out var currency))
        {
            throw answer.Unusable("the account has no currency, or one the bank does not know");
        }

        return Wire.Member(answer.Body, "summary", "accountBalance") is { } member && Wire.TryNumber(member, out var amount) && Money.TryOf(amount, currency, out var balance)
            ? new FineractAccount(id, product, balance)
            : throw answer.Unusable($"the account has no balance, or none that fits {currency.Code}");
    }

    /// <summary>The GL account the product names as its control account, whichever that is (R13).</summary>
    public async Task<long> ControlAccount(FineractAccount account, CancellationToken cancellationToken)
    {
        var answer = await Answer("/savingsproducts/" + account.ProductId.ToString(CultureInfo.InvariantCulture), string.Empty, cancellationToken);
        return Wire.Id(answer.Body, "accountingMappings", "savingsControlAccount", "id") ?? throw answer.Unusable("the product names no control account");
    }

    /// <summary>The entries of the account's journal after the first <paramref name="offset"/>, at most so many, by id (R14, R21).</summary>
    public async Task<IReadOnlyList<JournalEntry>> Entries(FineractAccount account, long controlAccount, long offset, int limit, CancellationToken cancellationToken)
    {
        var (answer, entries) = await Journal(account, controlAccount, offset, limit, "&transactionDetails=true", cancellationToken);
        return entries.Any(entry => Wire.Id(entry.Json, "entityId") != account.Id || Wire.Id(entry.Json, "glAccountId") != controlAccount)
            ? throw answer.Unusable("an entry is of another account")
            : entries;
    }

    /// <summary>The ids alone of the same entries, for the second look of R23.</summary>
    public async Task<IReadOnlyList<long>> Ids(FineractAccount account, long controlAccount, long offset, int limit, CancellationToken cancellationToken)
    {
        var (_, entries) = await Journal(account, controlAccount, offset, limit, string.Empty, cancellationToken);
        return [.. entries.Select(entry => entry.Id)];
    }

    private async Task<(FineractResponse.Answer Answer, List<JournalEntry> Entries)> Journal(
        FineractAccount account, long controlAccount, long offset, int limit, string details, CancellationToken cancellationToken)
    {
        var query = string.Create(
            CultureInfo.InvariantCulture,
            $"savingsId={account.Id}&glAccountId={controlAccount}&orderBy=id&sortOrder=ASC&offset={offset}&limit={limit}{details}");
        var answer = await Answer("/journalentries", query, cancellationToken);
        if (Wire.Member(answer.Body, "pageItems") is not { ValueKind: JsonValueKind.Array } items)
        {
            throw answer.Unusable("it has no list of entries");
        }

        if (items.GetArrayLength() > limit)
        {
            throw answer.Unusable("it has more entries than were asked for");
        }

        var entries = new List<JournalEntry>(items.GetArrayLength());
        foreach (var item in items.EnumerateArray())
        {
            var id = Wire.Id(item, "id") ?? throw answer.Unusable("an entry has no id");
            if (entries.Count > 0 && entries[^1].Id >= id)
            {
                throw answer.Unusable("the ids of its entries do not rise");
            }

            entries.Add(new JournalEntry(id, item));
        }

        return (answer, entries);
    }
}
