namespace MyBank.Architecture.Tests;

/// <summary>One assembly of a case: a project under src/ by its short name, or the stand-in for a package.</summary>
public sealed record CaseAssembly(string Name, bool IsProject, IReadOnlyList<(string Path, string Text)> Sources)
{
    /// <summary>The file name the assembly gets, without ".dll": MyBank.&lt;short name&gt; for a project.</summary>
    public string AssemblyName => IsProject ? $"MyBank.{Name}" : Name;
}

/// <summary>
/// The clean set of the SK4 spec: assemblies that break no rule and use what the rules allow. Every case starts
/// from it and adds one thing. The assemblies are compiled in the order listed, and each one is compiled against
/// all those before it.
/// </summary>
public static class CleanSet
{
    /// <summary>The name of the assembly that stands for a package: no project, and no part of the base class library.</summary>
    public const string Package = "Some.Package";

    public static IReadOnlyList<CaseAssembly> Assemblies { get; } =
    [
        new(Package, IsProject: false,
        [
            ("src/Some.Package/Widget.cs", """
                using System;

                namespace Some.Package;

                public sealed class Widget
                {
                    public static Widget Make() => new();
                }

                [AttributeUsage(AttributeTargets.All)]
                public sealed class MarkerAttribute : Attribute
                {
                }
                """),
            ("src/Some.Package/EntityFrameworkCore.cs", """
                using System.Threading;
                using System.Threading.Tasks;

                // Stand-ins for the members of EF Core that CH2 R15 names, with their real full names.
                namespace Microsoft.EntityFrameworkCore.Infrastructure
                {
                    public class DatabaseFacade
                    {
                        public bool EnsureCreated() => true;

                        public Task<bool> EnsureCreatedAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);

                        public bool EnsureDeleted() => true;

                        public Task<bool> EnsureDeletedAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);

                        public bool CanConnect() => true;
                    }
                }

                namespace Microsoft.EntityFrameworkCore
                {
                    public class DbContext
                    {
                        public Infrastructure.DatabaseFacade Database { get; } = new();
                    }

                    public static class RelationalDatabaseFacadeExtensions
                    {
                        public static void Migrate(this Infrastructure.DatabaseFacade database)
                        {
                        }

                        public static Task MigrateAsync(this Infrastructure.DatabaseFacade database, CancellationToken cancellationToken = default) => Task.CompletedTask;
                    }
                }
                """),
        ]),
        new("Primitives", IsProject: true,
        [
            ("src/Primitives/Amount.cs", """
                using System;

                namespace MyBank.Primitives;

                public readonly record struct Amount(decimal Value)
                {
                    public Amount Rounded() => new(Math.Round(Value, 2, MidpointRounding.ToEven));

                    public double ForDisplay() => (double)Value;

                    public static TimeZoneInfo Zone(string id) => TimeZoneInfo.FindSystemTimeZoneById(id);
                }
                """),
        ]),
        new("Platform", IsProject: true,
        [
            ("src/Platform/Outbox.cs", """
                namespace MyBank.Platform;

                public sealed class Outbox
                {
                    public int Count { get; private set; }

                    public void Add(string message) => Count += message.Length > 0 ? 1 : 0;
                }
                """),
        ]),
        new("Core.Ledger", IsProject: true,
        [
            ("src/Core.Ledger/Domain/Journal.cs", """
                using System.Collections.Generic;
                using System.Linq;
                using MyBank.Primitives;

                namespace MyBank.Core.Ledger.Domain;

                public sealed record Entry(string Account, decimal Amount);

                public sealed class Journal
                {
                    private readonly List<Entry> _entries = new();

                    public void Add(Entry entry) => _entries.Add(entry);

                    public decimal Total() => _entries.Where(entry => entry.Amount > 0m).Sum(entry => entry.Amount) * 2m - 1m;

                    public Amount Balance() => new Amount(_entries.Sum(entry => entry.Amount)).Rounded();
                }
                """),
            ("src/Core.Ledger/Domain/Postings/Posting.cs", """
                using System.Collections.Generic;
                using System.Linq;

                namespace MyBank.Core.Ledger.Domain.Postings;

                public sealed class Posting(IReadOnlyList<Entry> entries)
                {
                    public IReadOnlyList<Entry> Entries { get; } = entries;

                    public bool Balances => Entries.Sum(entry => entry.Amount) == 0m;
                }
                """),
            ("src/Core.Ledger/LedgerStore.cs", """
                using System;
                using System.Data;
                using System.IO;
                using System.Threading;
                using System.Threading.Tasks;
                using Some.Package;

                namespace MyBank.Core.Ledger;

                public sealed class LedgerStore(TimeProvider time)
                {
                    public const string Lock =
                        "EXEC sp_getapplock @Resource = 'ledger', @LockMode = 'Exclusive'; " +
                        "SELECT GetDateOfBirth FROM core.Person WHERE At < @current_date";

                    public static string Describe(Widget widget) => widget.GetType().Name;

                    public static string Read(Stream stream, IDbConnection connection) => connection.Database + stream.Length;

                    public async Task<TimeSpan> Wait(CancellationToken token)
                    {
                        var start = time.GetTimestamp();
                        var now = time.GetUtcNow();
                        await Task.Delay(TimeSpan.FromSeconds(1), time, token);
                        await Task.CompletedTask.WaitAsync(TimeSpan.FromSeconds(1), time, token);
                        using var source = new CancellationTokenSource(TimeSpan.FromSeconds(1), time);
                        using var periodic = new PeriodicTimer(TimeSpan.FromSeconds(1), time);
                        using var timer = time.CreateTimer(_ => { }, null, TimeSpan.Zero, TimeSpan.FromSeconds(1));
                        return time.GetElapsedTime(start) + (now - now);
                    }

                    public static decimal Numbers(int count, double rate, decimal amount, decimal other)
                    {
                        decimal fromCount = count;
                        float narrow = (float)rate;
                        var rounded = Math.Round(rate);
                        return Math.Abs(amount) + Math.Max(amount, other) + Math.Sign(amount) + fromCount
                            + (narrow > 0 && rounded > 0 ? 1 : 0);
                    }
                }
                """),
        ]),
        new("Core.Accounts", IsProject: true,
        [
            ("src/Core.Accounts/Domain/Account.cs", """
                using System.Collections.Generic;
                using System.Threading.Tasks;
                using MyBank.Core.Ledger.Domain;
                using MyBank.Primitives;

                namespace MyBank.Core.Accounts.Domain;

                public sealed class Account
                {
                    public async Task<decimal> BalanceAsync(Journal journal)
                    {
                        await Task.Yield();
                        return journal.Total() + new Amount(1m).Value;
                    }

                    public IEnumerable<Entry> Entries(Journal journal)
                    {
                        yield return new Entry("A", journal.Total());
                        yield return new Entry("B", -journal.Total());
                    }
                }
                """),
        ]),
        new("Backends.Port", IsProject: true, []),
        new("BankApi", IsProject: true,
        [
            ("src/BankApi/Clock.cs", """
                using System;
                using System.Diagnostics;

                namespace MyBank.BankApi;

                public static class Clock
                {
                    public static TimeProvider Provider() => TimeProvider.System;

                    public static DateTime Started() => DateTime.UtcNow;

                    public static Stopwatch Watch() => Stopwatch.StartNew();
                }
                """),
        ]),
    ];
}
