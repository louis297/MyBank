using System.Reflection;

namespace MyBank.Primitives.Tests;

/// <summary>CH2 R4: a business date is one calendar date, never made from a clock.</summary>
public class BusinessDateTests
{
    [Test]
    public void A_business_date_is_written_yyyy_MM_dd()
    {
        Assert.That(BusinessDate.Of(2026, 12, 21).ToString(), Is.EqualTo("2026-12-21"));
        Assert.That(BusinessDate.Of(2027, 1, 1).ToString(), Is.EqualTo("2027-01-01"));
    }

    [Test]
    public void A_business_date_moves_by_days()
    {
        var date = BusinessDate.Of(2026, 12, 21);

        Assert.That(date.AddDays(11), Is.EqualTo(BusinessDate.Of(2027, 1, 1)));
        Assert.That(date.AddDays(-21), Is.EqualTo(BusinessDate.Of(2026, 11, 30)));
    }

    [Test]
    public void Business_dates_compare()
    {
        var first = BusinessDate.Of(2026, 12, 21);
        var second = BusinessDate.Of(2026, 12, 22);

        Assert.That(first < second, Is.True);
        Assert.That(second > first, Is.True);
        Assert.That(first.CompareTo(second), Is.Negative);
        Assert.That(first == BusinessDate.FromDateOnly(new DateOnly(2026, 12, 21)), Is.True);
        Assert.That(first != second, Is.True);
    }

    [Test]
    public void A_business_date_is_made_from_a_DateOnly_and_gives_it_back()
    {
        var date = new DateOnly(2026, 12, 5);

        Assert.That(BusinessDate.FromDateOnly(date).ToDateOnly(), Is.EqualTo(date));
    }

    [Test]
    public void A_date_that_does_not_exist_makes_none()
    {
        Assert.That(BusinessDate.TryOf(2026, 2, 30, out var date), Is.False);
        Assert.That(date, Is.Null);
        Assert.That(() => BusinessDate.Of(2026, 2, 30), Throws.InstanceOf<ArgumentException>());
        Assert.That(BusinessDate.TryOf(2028, 2, 29, out var leap), Is.True);
        Assert.That(leap, Is.EqualTo(BusinessDate.Of(2028, 2, 29)));
    }

    [Test]
    public void No_public_member_takes_a_clock_or_a_time()
    {
        Type[] clocks = [typeof(TimeProvider), typeof(DateTime), typeof(DateTimeOffset)];
        var members = typeof(BusinessDate).GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance);

        var taking = members.OfType<MethodBase>()
            .Where(method => method.GetParameters().Any(parameter => clocks.Contains(parameter.ParameterType)))
            .Select(method => method.Name);
        var holding = members.OfType<PropertyInfo>()
            .Where(property => clocks.Contains(property.PropertyType))
            .Select(property => property.Name);

        Assert.That(taking.Concat(holding), Is.Empty);
    }
}
