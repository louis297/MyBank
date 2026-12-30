namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3 R8, R9: an account of the plan. Its number is made from its customer's serial and its own suffix. Its product
/// is one its customer may have. Only an unused account has a closing date.
/// </summary>
public sealed record PlannedAccount
{
    public PlannedAccount(PlannedCustomer customer, Product product, int suffix, DateOnly openedOn, DateOnly? closedOn)
    {
        var corporate = product.ShortName.StartsWith('C');
        if (corporate != (customer.Kind == CustomerKind.Entity))
        {
            throw new ArgumentException($"The customer {customer.Number} may not have the product {product.ShortName}.", nameof(product));
        }

        Number = AccountNumber.Make(customer.Serial, suffix)
            ?? throw new ArgumentException($"The serial {customer.Serial} gives no account number.", nameof(customer));
        Customer = customer;
        Product = product;
        Currency = CurrencyTable.Find(product.Currency)!;
        OpenedOn = openedOn;
        ClosedOn = closedOn;
    }

    public AccountNumber Number { get; }

    public PlannedCustomer Customer { get; }

    public Product Product { get; }

    public Currency Currency { get; }

    public DateOnly OpenedOn { get; }

    /// <summary>R8, R14: the closing date of an unused account, or null for an account in use.</summary>
    public DateOnly? ClosedOn { get; }

    /// <summary>MG6 R11: the account's fate.</summary>
    public Fate Fate { get; init; } = Fate.None;

    /// <summary>R8: an account in use has business and is never closed.</summary>
    public bool InUse => ClosedOn is null;

    /// <summary>An account on a corporate product.</summary>
    public bool Corporate => Customer.Kind == CustomerKind.Entity;
}
