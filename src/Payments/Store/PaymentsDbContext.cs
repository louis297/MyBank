using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBank.Platform;

namespace MyBank.Payments.Store;

/// <summary>
/// The context of the payments module's store (CH4 R14, R27): the four tables of <c>0004_payment_instructions.sql</c>, in
/// the module schema <c>payments</c>, and no other. It is made through Platform, from <c>ConnectionStrings:Payments</c>.
/// </summary>
public sealed class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : DbContext(options)
{
    public const string Schema = "payments";

    public DbSet<PaymentInstructionRecord> Instructions => Set<PaymentInstructionRecord>();

    public DbSet<BookingRecord> Bookings => Set<BookingRecord>();

    public DbSet<PaymentAnswerRecord> Answers => Set<PaymentAnswerRecord>();

    public DbSet<PaymentStateRecord> States => Set<PaymentStateRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PaymentInstructionRecord>(Instruction);
        modelBuilder.Entity<BookingRecord>(Booking);
        modelBuilder.Entity<PaymentAnswerRecord>(Answer);
        modelBuilder.Entity<PaymentStateRecord>(State);
    }

    private static void Instruction(EntityTypeBuilder<PaymentInstructionRecord> instruction)
    {
        instruction.ToTable("PaymentInstruction", Schema);
        instruction.HasKey(row => row.PaymentId);
        Text(instruction.Property(row => row.PaymentId), 35);
        Text(instruction.Property(row => row.CorporateCustomerId), 35);
        Text(instruction.Property(row => row.InstructionId), 35);
        Text(instruction.Property(row => row.AccountNumber), 19);
        instruction.Property(row => row.Currency).AsCurrency();
        instruction.Amount("Amount", "_amount", nameof(PaymentInstructionRecord.Currency));
        Text(instruction.Property(row => row.PayeeName), 280);
        Text(instruction.Property(row => row.PayeeAccount), 68);
        Text(instruction.Property(row => row.Reference), 280);
        instruction.Property(row => row.ReceivedAt).AsInstant();
    }

    // The foreign keys are in the model too, so that one save writes the instruction before the rows that name it.
    private static void Booking(EntityTypeBuilder<BookingRecord> booking)
    {
        booking.ToTable("Booking", Schema);
        booking.HasKey(row => row.BookingReference);
        Text(booking.Property(row => row.BookingReference), 35);
        Text(booking.Property(row => row.PaymentId), 35);
        Text(booking.Property(row => row.Direction), 6);
        booking.Property(row => row.RecordedAt).AsInstant();
        booking.HasOne<PaymentInstructionRecord>().WithMany().HasForeignKey(row => row.PaymentId).OnDelete(DeleteBehavior.NoAction);
    }

    private static void Answer(EntityTypeBuilder<PaymentAnswerRecord> answer)
    {
        answer.ToTable("PaymentAnswer", Schema);
        answer.HasKey(row => row.PaymentId);
        Text(answer.Property(row => row.PaymentId), 35);
        Text(answer.Property(row => row.Answer), 8);
        Text(answer.Property(row => row.RejectionReason), 4);
        answer.Property(row => row.AnsweredAt).AsInstant();
        Text(answer.Property(row => row.AnsweredBy), 10);
        answer.HasOne<PaymentInstructionRecord>().WithOne().HasForeignKey<PaymentAnswerRecord>(row => row.PaymentId).OnDelete(DeleteBehavior.NoAction);
    }

    private static void State(EntityTypeBuilder<PaymentStateRecord> state)
    {
        state.ToTable("PaymentState", Schema);
        state.HasKey(row => row.PaymentId);
        Text(state.Property(row => row.PaymentId), 35);
        Text(state.Property(row => row.State), 10);
        state.Property(row => row.Since).AsInstant();
        state.HasOne<PaymentInstructionRecord>().WithOne().HasForeignKey<PaymentStateRecord>(row => row.PaymentId).OnDelete(DeleteBehavior.NoAction);
    }

    /// <summary>A text column: nvarchar of its length, matched exactly in the binary collation.</summary>
    private static void Text<T>(PropertyBuilder<T> property, int length) =>
        property.HasMaxLength(length).IsUnicode().UseCollation(Columns.BinaryCollation);
}
