using MyBank.Core.Accounts.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Domain;

/// <summary>The interest that an account was paid on a date, and the tax that was withheld from it.</summary>
internal sealed record PaymentOnADate(BusinessDate Date, decimal Interest, decimal Tax);

/// <summary>The states that the legacy figures have for an account (MG8 R15).</summary>
internal enum LegacyState
{
    Open,
    Closed,
    NotOpened,
}

/// <summary>What the legacy bank holds of an account at the end of a run, and what it did to it in the run (MG8 R15).</summary>
/// <param name="State">Its state.</param>
/// <param name="Balance">Its balance.</param>
/// <param name="OnHold">What is on hold.</param>
/// <param name="TaxWithheldBefore">The tax that was withheld on or before the day that the package is as at.</param>
/// <param name="Payments">What was paid and withheld on each date after it.</param>
internal sealed record LegacySide(LegacyState State, decimal Balance, decimal OnHold, decimal TaxWithheldBefore, IReadOnlyList<PaymentOnADate> Payments);

/// <summary>What the new core holds of an account at the end of a run, and what it did to it in the run (MG8 R23).</summary>
/// <param name="State">Its state.</param>
/// <param name="Balance">Its kept balance.</param>
/// <param name="OnHold">What is on hold.</param>
/// <param name="Payments">Its interest payments after the day that the package is as at, each with its tax.</param>
internal sealed record CoreSide(AccountState State, decimal Balance, decimal OnHold, IReadOnlyList<PaymentOnADate> Payments);

/// <summary>An account of a parallel run that did not leave it, with both sides and what the allowed difference rules look at (MG8 R24 and R25).</summary>
internal sealed record AccountOfARun
{
    public required AccountNumber Number { get; init; }

    public required Currency Currency { get; init; }

    /// <summary>The rate that the package names for its product, in percent a year, or null when it names none.</summary>
    public required decimal? Rate { get; init; }

    /// <summary>Whether the package gives tax data of its customer.</summary>
    public required bool HasTaxData { get; init; }

    /// <summary>The rate of tax that the customer chose, in percent, or null when the package gives none.</summary>
    public required decimal? ChosenRate { get; init; }

    /// <summary>The rate at which the new core has to withhold from its customer, in percent (<see cref="Domain.RateOfTax"/>).</summary>
    public required decimal RateOfTax { get; init; }

    /// <summary>
    /// What the new core has to pay it on the payment date when the legacy bank pays it no interest, not rounded (<see cref="InterestOfARun"/>). Null for an account
    /// under a product for which the package names a rate.
    /// </summary>
    public required decimal? InterestOfItsOwn { get; init; }

    /// <summary>The day on which the legacy bank opened it, as the package brings it.</summary>
    public required BusinessDate FirstOpenedOn { get; init; }

    /// <summary>Whether the new core has to make it dormant in the run (<see cref="DormancyInARun"/>).</summary>
    public required bool HasToBeDormant { get; init; }

    /// <summary>The dates of the run.</summary>
    public required DatesOfARun Dates { get; init; }

    public required CoreSide Core { get; init; }

    public required LegacySide Legacy { get; init; }
}
