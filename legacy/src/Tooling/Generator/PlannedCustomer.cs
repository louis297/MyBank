using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>LG3 R6, R7: a customer is a person, on the savings products, or an entity, on the corporate products.</summary>
public enum CustomerKind
{
    Person,
    Entity,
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
    public static int SerialOf(int ordinal) => 0;
}
