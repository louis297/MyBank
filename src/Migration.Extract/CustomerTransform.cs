using System.Text;
using MyBank.Migration.Extract.Domain;

namespace MyBank.Migration.Extract;

/// <summary>MG2 R22 and R23, and the cleansing rules CR8 to CR11: the customers that a package brings, each with its tax data.</summary>
internal sealed class CustomerTransform
{
    private readonly ILookup<string, ReadRecord> _identifiers;
    private readonly ILookup<string, ReadRecord> _takenOn;

    /// <summary>The percentage of each tax component, by its tax group.</summary>
    private readonly ILookup<string, decimal> _percentages;
    private readonly WhatWasDone _done;

    private CustomerTransform(ExtractAsRead extract, WhatWasDone done)
    {
        _identifiers = extract.Records[DataFile.Identifiers].ToLookup(identifier => identifier.Text("client"));
        _takenOn = extract.Records[DataFile.Accounts].Where(AccountTransform.IsTakenOn).ToLookup(account => account.Text("client"));
        _percentages = extract.Records[DataFile.Taxes].ToLookup(tax => tax.Text("group"), tax => tax.AmountOrNull("percentage")!.Value);
        _done = done;
    }

    /// <summary>The customers that are brought: those of whom an account is taken on. Any other is left out, by CR8.</summary>
    public static IReadOnlyList<BroughtCustomer> Of(ExtractAsRead extract, WhatWasDone done)
    {
        var transform = new CustomerTransform(extract, done);
        var brought = new List<BroughtCustomer>();
        foreach (var customer in extract.Records[DataFile.Customers])
        {
            var number = customer.Text("externalId");
            if (!transform._takenOn.Contains(number))
            {
                done.Named(8, number, transform.TaxNumbers(number).Any() ? "held" : "none");
            }
            else
            {
                brought.Add(transform.Bring(customer, number));
            }
        }

        transform.NameThoseWithOneTaxNumber(brought);
        return brought;
    }

    private BroughtCustomer Bring(ReadRecord customer, string number)
    {
        if (CustomerNumber.Read(number) is not { } read)
        {
            _done.Stop("customer-number-unread", number);
        }
        else if (!read.IsFree)
        {
            _done.Stop("customer-number-issued", number);
        }

        if (customer.Text("status") != LegacyCodes.ActiveCustomer)
        {
            _done.Stop("customer-not-active", number);
        }

        if (customer.DateOrNull("closedOnDate") is not null)
        {
            _done.Stop("customer-closed", number);
        }

        var kind = Mapping.FindCustomerKind(customer.TextOrNull("legalForm"));
        if (kind is null)
        {
            _done.Stop("legal-form-unknown", number);
        }

        var name = customer.TextOrNull("displayName") ?? string.Empty;
        if (name.EnumerateRunes().Count() is 0 or > Mapping.LongestText || name.EnumerateRunes().Any(Rune.IsControl))
        {
            _done.Stop("name-not-taken", number);
        }

        HoldTheWithholdingToTheKind(number, kind);

        return new BroughtCustomer(number, kind ?? string.Empty, name, TaxDataOf(number, kind));
    }

    /// <summary>
    /// MG2 R23: the legacy bank withheld by the account, and the new core withholds by the customer. The two are the same for a person from all of whose accounts it
    /// withheld, or from none, and for an organisation from which it withheld nothing.
    /// </summary>
    private void HoldTheWithholdingToTheKind(string customer, string? kind)
    {
        var withheld = _takenOn[customer].Select(Withholds).ToHashSet();
        if (kind == Mapping.Person && withheld.Count > 1)
        {
            _done.Stop("withholding-mixed", customer);
        }
        else if (kind == Mapping.Organisation && withheld.Contains(true))
        {
            _done.Stop("withholding-of-organisation", customer);
        }
    }

    private static bool Withholds(ReadRecord account) => account.FlagOrNull("withHoldTax") == true;

    /// <summary>MG2 R23: the tax data that a customer's one tax number gives, or none.</summary>
    private TaxData? TaxDataOf(string customer, string? kind)
    {
        foreach (var identifier in _identifiers[customer])
        {
            if (identifier.Text("documentType") != TaxNumber.IdentifierType)
            {
                _done.Stop("identifier-type-unknown", customer);
            }

            if (identifier.Text("status") != LegacyCodes.ActiveIdentifier)
            {
                _done.Stop("identifier-not-active", customer);
            }
        }

        switch (TaxNumbers(customer).ToList())
        {
            case []:
                _done.Named(10, customer, "none");
                return null;
            case [{ Number: { } number } taxNumber]:
                if (taxNumber.Spelling == TaxNumberSpelling.Spelled)
                {
                    _done.Named(9, customer);
                }

                return new TaxData(number, kind == Mapping.Person ? ChosenRateOf(customer) : null);
            case [var taxNumber]:
                _done.Named(10, customer, taxNumber.Spelling == TaxNumberSpelling.Fails ? "fails" : "text");
                return null;
            default:
                _done.Stop("two-tax-numbers", customer);
                return null;
        }
    }

    private IEnumerable<TaxNumber> TaxNumbers(string customer) =>
        _identifiers[customer].Where(identifier => identifier.Text("documentType") == TaxNumber.IdentifierType).Select(identifier => TaxNumber.Of(identifier.Text("documentKey")));

    /// <summary>
    /// The rate at which the legacy bank withheld from a person: the percentage of the one tax component of the tax group that the
    /// accounts that withhold name. The mapping has a row for one percentage.
    /// </summary>
    private decimal? ChosenRateOf(string customer)
    {
        var components = _takenOn[customer].Where(Withholds).Select(account => _percentages[account.TextOrNull("taxGroup") ?? string.Empty].ToList()).ToList();
        if (components.Count > 0 && components.All(group => group is [Mapping.ChosenRate]))
        {
            return Mapping.ChosenRate;
        }

        _done.Stop("chosen-rate-unread", customer);
        return null;
    }

    /// <summary>CR11: nothing changes. Each customer that is brought with a tax number that another is brought with is named with the others.</summary>
    private void NameThoseWithOneTaxNumber(IReadOnlyList<BroughtCustomer> brought)
    {
        foreach (var sharing in brought.Where(customer => customer.TaxData is not null).GroupBy(customer => customer.TaxData!.TaxNumber, customer => customer.Number).Where(group => group.Count() > 1))
        {
            foreach (var customer in sharing)
            {
                _done.Named(11, customer, [.. sharing.Where(other => other != customer).Order(StringComparer.Ordinal)]);
            }
        }
    }
}
