using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBank.Platform;

namespace MyBank.Core.Eod.Store;

/// <summary>
/// The context of the store of Core.Eod (PE3 R4): the two tables of <c>0022_eod_steps.sql</c> in the module schema <c>core</c>, and no other:
/// none of the ledger, whose history the first of them points to. It is made through Platform, from <c>ConnectionStrings:Core</c>.
/// </summary>
public sealed class EodDbContext(DbContextOptions<EodDbContext> options) : DbContext(options)
{
    public const string Schema = "core";

    public DbSet<EodStepBegunRecord> StepsBegun => Set<EodStepBegunRecord>();

    public DbSet<EodStepEndedRecord> StepsEnded => Set<EodStepEndedRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EodStepBegunRecord>(StepBegun);
        modelBuilder.Entity<EodStepEndedRecord>(StepEnded);
    }

    private static void StepBegun(EntityTypeBuilder<EodStepBegunRecord> begun)
    {
        begun.ToTable("EodStepBegun", Schema);
        begun.HasKey(row => row.EodStepId);
        begun.Property(row => row.EodStepId).UseIdentityColumn();
        begun.Property(row => row.BusinessDate).AsBusinessDate();
        Text(begun.Property(row => row.Step), 35);
        Text(begun.Property(row => row.DateState), 7);
        begun.Property(row => row.BegunAt).AsInstant();
    }

    private static void StepEnded(EntityTypeBuilder<EodStepEndedRecord> ended)
    {
        ended.ToTable("EodStepEnded", Schema);
        ended.HasKey(row => row.EodStepId);
        ended.HasOne<EodStepBegunRecord>().WithOne().HasForeignKey<EodStepEndedRecord>(row => row.EodStepId).OnDelete(DeleteBehavior.NoAction);
        ended.Property(row => row.EodStepId).ValueGeneratedNever();
        ended.Property(row => row.EndedAt).AsInstant();
    }

    /// <summary>Text that is matched exactly is in the binary collation.</summary>
    private static void Text(PropertyBuilder<string> property, int length) => property.HasMaxLength(length).UseCollation(Columns.BinaryCollation);
}
