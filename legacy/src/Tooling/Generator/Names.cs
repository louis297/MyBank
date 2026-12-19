namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3 R7: the names an ordinary customer is given, each drawn from a list of 40. They are common names, no name has
/// a space in it, and every pairing is by chance.
/// </summary>
public static class Names
{
    public static IReadOnlyList<string> Given { get; } =
    [
        "Olivia", "Jack", "Charlotte", "Oliver", "Isla", "Noah", "Amelia", "Leo", "Ava", "George",
        "Mia", "James", "Sophie", "William", "Ella", "Thomas", "Grace", "Lucas", "Ruby", "Henry",
        "Emily", "Samuel", "Lily", "Daniel", "Chloe", "Benjamin", "Hannah", "Liam", "Zoe", "Ethan",
        "Anna", "David", "Maria", "Joseph", "Sarah", "Michael", "Laura", "Peter", "Emma", "Paul",
    ];

    public static IReadOnlyList<string> Family { get; } =
    [
        "Smith", "Williams", "Brown", "Wilson", "Taylor", "Jones", "Martin", "Anderson", "Thompson", "White",
        "Walker", "Harris", "Clark", "Lewis", "Young", "King", "Wright", "Scott", "Green", "Baker",
        "Hall", "Allen", "Campbell", "Mitchell", "Roberts", "Turner", "Phillips", "Evans", "Edwards", "Collins",
        "Stewart", "Morris", "Murphy", "Cook", "Rogers", "Morgan", "Cooper", "Bell", "Ward", "Wood",
    ];
}
