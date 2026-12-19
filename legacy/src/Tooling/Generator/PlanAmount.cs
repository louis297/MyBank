namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3 R10: an amount of the plan: a whole number of minor units of its currency, greater than zero.
/// </summary>
public sealed record PlanAmount(long Minor, Currency Currency);
