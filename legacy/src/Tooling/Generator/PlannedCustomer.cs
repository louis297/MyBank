using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>LG3 R6, R7: a customer is a person, on the savings products, or an entity, on the corporate products.</summary>
public enum CustomerKind
{
    Person,
    Entity,
}

/// <summary>MG6 R19: what the legacy bank holds of a customer's tax number.</summary>
public enum TaxNumberForm
{
    /// <summary>The number of R7, as its digits.</summary>
    Digits,

    /// <summary>That number, spelled with hyphens.</summary>
    Spelled,

    /// <summary>A number that fails the check.</summary>
    Fails,

    /// <summary>A text that is no number.</summary>
    Text,

    /// <summary>Nothing: the plan has no step that gives the customer a tax number.</summary>
    None,
}

/// <summary>
/// LG3 R5 to R7, R9: a customer of the plan. A person has a given name and a family name, an entity one name. Its
/// customer number is <c>C</c> and six digits, and its serial is the one its account numbers are made from.
/// </summary>
public sealed record PlannedCustomer
{
    /// <summary>R9: a bank can have this many customers at most.</summary>
    public const int MostCustomers = 90_000;

    private PlannedCustomer(int ordinal, CustomerKind kind, string? givenName, string? familyName, string? fullName, DateOnly openedOn)
    {
        Ordinal = ordinal;
        Number = "C" + ordinal.ToString("D6", CultureInfo.InvariantCulture);
        Serial = SerialOf(ordinal);
        Kind = kind;
        GivenName = givenName;
        FamilyName = familyName;
        FullName = fullName;
        OpenedOn = openedOn;
    }

    /// <summary>The n of the n-th customer number, from 1.</summary>
    public int Ordinal { get; }

    /// <summary>R5: the customer number, from <c>C000001</c>.</summary>
    public string Number { get; }

    /// <summary>R9: the serial its account numbers are made from.</summary>
    public int Serial { get; }

    public CustomerKind Kind { get; }

    public string? GivenName { get; }

    public string? FamilyName { get; }

    /// <summary>The one name of an entity.</summary>
    public string? FullName { get; }

    /// <summary>The business date the plan opens it on.</summary>
    public DateOnly OpenedOn { get; }

    /// <summary>MG6 R7: the customer's tax number, when the plan gives it one.</summary>
    public TaxNumber? TaxNumber { get; init; }

    /// <summary>MG6 R18, R19: how the legacy bank holds it.</summary>
    public TaxNumberForm TaxNumberForm { get; init; }

    /// <summary>MG6 R18, R19: the text that the legacy bank holds as the customer's tax number, or null when it holds none.</summary>
    public string? TaxNumberText => TaxNumberForm switch
    {
        TaxNumberForm.Digits => TaxNumber?.Text,
        TaxNumberForm.Spelled => TaxNumber?.Spelled,
        TaxNumberForm.Fails => TaxNumber?.Failing,
        TaxNumberForm.Text => $"applied for {Number}",
        _ => null,
    };

    /// <summary>MG6 R18: the customer who is the same person, when this one is a second number.</summary>
    public PlannedCustomer? SecondNumberOf { get; init; }

    /// <summary>A person with two names.</summary>
    public static PlannedCustomer Person(int ordinal, string givenName, string familyName, DateOnly openedOn) =>
        new(ordinal, CustomerKind.Person, givenName, familyName, null, openedOn);

    /// <summary>An entity with one name.</summary>
    public static PlannedCustomer Entity(int ordinal, string fullName, DateOnly openedOn) =>
        new(ordinal, CustomerKind.Entity, null, null, fullName, openedOn);

    /// <summary>
    /// R9: the serial of the customer with the n-th customer number: the n-th serial, counted from <c>000000</c>, that
    /// gives an account number. Refused above <see cref="MostCustomers"/>.
    /// </summary>
    public static int SerialOf(int ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(ordinal, 1);
        var serials = Serials.Value;
        return ordinal <= serials.Length
            ? serials[ordinal - 1]
            : throw new ToolingException($"A bank can have {MostCustomers:N0} customers at most: the plan needs one more.");
    }

    /// <summary>Every serial that gives an account number, in order. The suffix does not change whether one does.</summary>
    private static readonly Lazy<int[]> Serials = new(() =>
        [.. Enumerable.Range(0, AccountNumber.LastSerial + 1).Where(serial => AccountNumber.Make(serial, 0) is not null)]);
}
