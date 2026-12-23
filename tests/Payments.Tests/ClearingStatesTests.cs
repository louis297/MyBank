using Microsoft.Extensions.Configuration;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Primitives;

namespace MyBank.Payments.Tests;

/// <summary>CH5 R13, CH6 R14 and CH10 R13: which state may follow which.</summary>
public sealed class ClearingStatesTests
{
    [Test]
    public void A_state_is_followed_by_the_next_one_and_by_no_other()
    {
        Assert.That(Pairs<InstructionState>(ClearingStates.MayFollow), Is.EquivalentTo(new[]
        {
            (InstructionState.Received, InstructionState.Accepted), (InstructionState.Received, InstructionState.Rejected),
            (InstructionState.Accepted, InstructionState.Sent), (InstructionState.Sent, InstructionState.Returned),
        }));
        Assert.That(Pairs<ClearingBookingState>(ClearingStates.MayFollow), Is.EquivalentTo(new[]
        {
            (ClearingBookingState.Waiting, ClearingBookingState.Settling), (ClearingBookingState.Settling, ClearingBookingState.Booked),
            (ClearingBookingState.Settling, ClearingBookingState.Refused),
        }));
        Assert.That(Pairs<WindowState>(ClearingStates.MayFollow), Is.EquivalentTo(new[]
        {
            (WindowState.Requested, WindowState.Settling), (WindowState.Settling, WindowState.Settled),
        }));
    }

    [Test]
    public void A_return_debit_is_booked_or_refused_after_it_was_asked_for_and_never_goes_back() =>
        Assert.That(Pairs<ReturnDebitState>(ClearingStates.MayFollow), Is.EquivalentTo(new[]
        {
            (ReturnDebitState.Asking, ReturnDebitState.Booked), (ReturnDebitState.Asking, ReturnDebitState.Refused),
        }));

    [Test]
    public void What_a_payment_instruction_sent_may_come_back_and_what_a_return_instruction_sent_never()
    {
        var account = AccountNumber.Of("99-0001-0000002-000");
        Assert.That(ClearingStates.MayComeBack(new PaymentInstruction("c", "i", account, Money.Of(1m, Currency.FromCode("NZD")), new Payee("n", "a"), null)), Is.True);
        Assert.That(ClearingStates.MayComeBack(new ReturnInstruction("c", "i", account, "e")), Is.False);
    }

    private static IEnumerable<(T From, T To)> Pairs<T>(Func<T, T, bool> mayFollow)
        where T : struct, Enum =>
        Enum.GetValues<T>().SelectMany(from => Enum.GetValues<T>().Select(to => (from, to))).Where(pair => mayFollow(pair.from, pair.to));
}

/// <summary>CH5 R14 and R33: the setting of clearing.</summary>
public sealed class ClearingSettingsTests
{
    [TestCase(null, 10)]
    [TestCase("00:00:01", 1)]
    [TestCase("01:00:00", 3600)]
    public void An_interval_in_its_form_is_no_problem(string? interval, int seconds)
    {
        Assert.That(ClearingSettings.Check(Configuration(interval)), Is.Empty);
        Assert.That(ClearingSettings.From(Configuration(interval)).Interval, Is.EqualTo(TimeSpan.FromSeconds(seconds)));
    }

    [TestCase("00:00:00")]
    [TestCase("01:00:01")]
    [TestCase("soon")]
    public void An_interval_outside_its_form_is_a_problem_that_names_the_variable(string interval) =>
        Assert.That(ClearingSettings.Check(Configuration(interval)), Has.Exactly(1).Contains("Payments__Clearing__Interval"));

    private static IConfiguration Configuration(string? interval) => new ConfigurationBuilder()
        .AddInMemoryCollection(interval is null ? [] : new Dictionary<string, string?> { [ClearingSettings.IntervalKey] = interval })
        .Build();
}
