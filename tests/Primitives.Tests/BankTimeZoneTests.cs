using System.Globalization;
using System.Reflection;

namespace MyBank.Primitives.Tests;

/// <summary>CL1 R1: the bank's time zone turns a time of day into an instant and an instant into a calendar date.</summary>
public class BankTimeZoneTests
{
    [Test]
    public void An_id_the_machine_knows_makes_a_zone()
    {
        Assert.That(BankTimeZone.TryOf("Pacific/Auckland", out var zone), Is.True);
        Assert.That(zone, Is.Not.Null);
    }

    [TestCase("")]
    [TestCase(null)]
    [TestCase("Pacific/Nowhere")]
    public void An_id_with_no_rules_makes_none(string? id)
    {
        Assert.That(BankTimeZone.TryOf(id, out var zone), Is.False);
        Assert.That(zone, Is.Null);
    }

    [TestCase("2027-01-02", "00:00", "2027-01-01T11:00:00Z", TestName = "In summer the zone is 13 hours ahead")]
    [TestCase("2027-07-02", "00:00", "2027-07-01T12:00:00Z", TestName = "In winter the zone is 12 hours ahead")]
    [TestCase("2027-04-04", "02:30", "2027-04-03T13:30:00Z", TestName = "A time that occurs twice means its first occurrence")]
    [TestCase("2027-04-04", "03:00", "2027-04-03T15:00:00Z", TestName = "A time after the hour that occurs twice occurs once")]
    [TestCase("2027-09-26", "02:30", "2027-09-25T14:00:00Z", TestName = "A time that does not occur means the first instant after the gap")]
    [TestCase("2027-09-26", "02:00", "2027-09-25T14:00:00Z", TestName = "So does the first time that does not occur")]
    [TestCase("2027-09-26", "01:59", "2027-09-25T13:59:00Z", TestName = "The last minute before the gap occurs")]
    [TestCase("2027-09-26", "03:00", "2027-09-25T14:00:00Z", TestName = "The first time after the gap occurs")]
    public void A_time_of_day_on_a_date_is_an_instant(string date, string timeOfDay, string instant)
    {
        var found = InstantOf(date, timeOfDay);
        Assert.That(found, Is.EqualTo(Instant(instant)));
        Assert.That(found.Offset, Is.EqualTo(TimeSpan.Zero));
    }

    [TestCase("2027-01-01T10:59:59Z", "2027-01-01")]
    [TestCase("2027-01-01T11:00:00Z", "2027-01-02")]
    [TestCase("2027-01-02T00:00:00+13:00", "2027-01-02")]
    [TestCase("2027-01-01T23:59:59+13:00", "2027-01-01")]
    public void An_instant_is_on_a_calendar_date_whatever_offset_it_is_given_with(string instant, string date)
    {
        var at = DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture);
        Assert.That(Auckland().DateAt(at), Is.EqualTo(DateOnly.Parse(date, CultureInfo.InvariantCulture)));
        Assert.That(Auckland().DateAt(at), Is.EqualTo(Auckland().DateAt(at.ToUniversalTime())));
    }

    [Test]
    public void No_public_member_takes_a_clock_or_names_a_business_date()
    {
        Type[] kept = [typeof(TimeProvider), typeof(BusinessDate), typeof(BusinessDate?)];
        var named = typeof(BankTimeZone)
            .GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance)
            .OfType<MethodBase>()
            .SelectMany(method => method.GetParameters().Select(parameter => parameter.ParameterType)
                .Append(method is MethodInfo info ? info.ReturnType : typeof(void)))
            .Select(type => type.IsByRef ? type.GetElementType()! : type);

        Assert.That(named.Where(kept.Contains), Is.Empty);
    }

    private static DateTimeOffset InstantOf(string date, string timeOfDay) =>
        Auckland().InstantOf(DateOnly.Parse(date, CultureInfo.InvariantCulture), TimeOnly.Parse(timeOfDay, CultureInfo.InvariantCulture));

    private static DateTimeOffset Instant(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);

    private static BankTimeZone Auckland() =>
        BankTimeZone.TryOf("Pacific/Auckland", out var zone) ? zone : throw new InvalidOperationException("The machine has no rules for Pacific/Auckland.");
}
