using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Domain;

namespace MyBank.Migration.Domain;

/// <summary>
/// The layer <c>records</c> (MG5 R30): every customer and every account of the package against the core, and those of the batch in the core against the package. It
/// shows that each record went where the package says, and says nothing of whether the package is true. A name, a tax number and a stated reason are never said.
/// </summary>
internal static class RecordsLayer
{
    private const string Missing = "missing";
    private const string Extra = "extra";

    public static Layer Of(Package package, LoadedCore core)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(core);
        return new Layer
        {
            Name = "records",
            FirstSide = "package",
            Compared =
            [
                Compare("customers", "customer", package.Customers, its => its.Customer.Number.Value, core.Customers, its => its.Number.Value, WordsOf),
                Compare("accounts", "account", package.Accounts, its => its.Account.Number.Value, core.Accounts, its => its.Number.Value, WordsOf),
            ],
        };
    }

    private static ComparedRecords Compare<TPackage, TCore>(
        string of,
        string kind,
        IReadOnlyList<TPackage> package,
        Func<TPackage, string> numberOf,
        IReadOnlyList<TCore> core,
        Func<TCore, string> numberInTheCore,
        Func<TPackage, TCore, IEnumerable<DifferingWord>> wordsOf)
        where TCore : class
    {
        var (brought, held) = (package.ToDictionary(numberOf), core.ToDictionary(numberInTheCore));
        var differing = brought
            .Select(its => new DifferingRecord(kind, its.Key, held.TryGetValue(its.Key, out var found) ? [.. wordsOf(its.Value, found)] : [new DifferingWord(Missing)]))
            .Concat(held.Keys.Where(number => !brought.ContainsKey(number)).Select(number => new DifferingRecord(kind, number, [new DifferingWord(Extra)])))
            .Where(record => record.Words.Count > 0)
            .OrderBy(record => record.Number, StringComparer.Ordinal);
        return new ComparedRecords(of, package.Count, core.Count, [.. differing]);
    }

    private static IEnumerable<DifferingWord> WordsOf(PackageCustomer brought, CoreCustomer held)
    {
        var words = new (string Word, bool Agrees)[]
        {
            ("kind", held.Content.Kind == brought.Customer.Content.Kind),
            ("name", held.Content.Name == brought.Customer.Content.Name),
            ("taxData", held.TaxData == brought.TaxData),
        };
        return words.Where(its => !its.Agrees).Select(its => new DifferingWord(its.Word));
    }

    private static IEnumerable<DifferingWord> WordsOf(AccountWithInterest brought, CoreAccount held)
    {
        var account = brought.Account;
        var words = new (string Word, bool Agrees, (decimal, decimal?)? Figures)[]
        {
            ("customer", held.Customer == account.Customer, null),
            ("product", held.Product == account.Product, null),
            ("firstOpened", held.FirstOpenedOn == account.FirstOpenedOn, null),
            ("unusedSince", held.UnusedSince == account.UnusedSince, null),
            ("balance", held.Balance == account.Balance, (account.Balance.Amount, held.Balance.Amount)),
            ("onHold", held.OnHold == account.OnHold, (account.OnHold.Amount, held.OnHold.Amount)),
            ("holds", held.Holds.SequenceEqual(account.Holds), null),
            ("freeze", held.Freeze == account.Freeze, null),
            ("state", held.State == AccountState.Open, null),
        };
        return words.Where(its => !its.Agrees).Select(its => new DifferingWord(its.Word, its.Figures));
    }
}
