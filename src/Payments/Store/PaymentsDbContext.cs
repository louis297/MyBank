using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBank.Platform;

namespace MyBank.Payments.Store;

/// <summary>
/// The context of the payments module's store (CH4 R14, R27; CH5 R26; CH6 R31; CH10 R41): the four tables of
/// <c>0004_payment_instructions.sql</c>, the four of <c>0006_simulated_clearing.sql</c>, the two of
/// <c>0008_inward_payment_returns.sql</c> and the one of <c>0011_refused_bookings.sql</c>, in the module schema <c>payments</c>, and no other. It is made
/// through Platform, from <c>ConnectionStrings:Payments</c>.
/// </summary>
public sealed class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : DbContext(options)
{
    public const string Schema = "payments";

    public DbSet<PaymentInstructionRecord> Instructions => Set<PaymentInstructionRecord>();

    public DbSet<BookingRecord> Bookings => Set<BookingRecord>();

    public DbSet<PaymentAnswerRecord> Answers => Set<PaymentAnswerRecord>();

    public DbSet<PaymentStateRecord> States => Set<PaymentStateRecord>();

    public DbSet<SettlementWindowRecord> Windows => Set<SettlementWindowRecord>();

    public DbSet<InwardPaymentRecord> InwardPayments => Set<InwardPaymentRecord>();

    public DbSet<OutwardReturnRecord> Returns => Set<OutwardReturnRecord>();

    public DbSet<ClearingBookingRecord> ClearingBookings => Set<ClearingBookingRecord>();

    public DbSet<RecallRecord> Recalls => Set<RecallRecord>();

    public DbSet<ReturnDebitRecord> ReturnDebits => Set<ReturnDebitRecord>();

    public DbSet<BookingWaitRecord> BookingWaits => Set<BookingWaitRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PaymentInstructionRecord>(Instruction);
        modelBuilder.Entity<BookingRecord>(Booking);
        modelBuilder.Entity<PaymentAnswerRecord>(Answer);
        modelBuilder.Entity<PaymentStateRecord>(State);
        modelBuilder.Entity<SettlementWindowRecord>(Window);
        modelBuilder.Entity<InwardPaymentRecord>(InwardPayment);
        modelBuilder.Entity<OutwardReturnRecord>(Return);
        modelBuilder.Entity<ClearingBookingRecord>(ClearingBooking);
        modelBuilder.Entity<RecallRecord>(Recall);
        modelBuilder.Entity<ReturnDebitRecord>(ReturnDebit);
        modelBuilder.Entity<BookingWaitRecord>(BookingWait);
    }

    private static void Instruction(EntityTypeBuilder<PaymentInstructionRecord> instruction)
    {
        instruction.ToTable("PaymentInstruction", Schema);
        instruction.HasKey(row => row.PaymentId);
        Text(instruction.Property(row => row.PaymentId), 35);
        Text(instruction.Property(row => row.CorporateCustomerId), 35);
        Text(instruction.Property(row => row.InstructionId), 35);
        Text(instruction.Property(row => row.AccountNumber), 19);
        instruction.Property(row => row.Currency!).AsCurrency();
        instruction.OptionalAmount("Amount", "_amount", nameof(PaymentInstructionRecord.Currency));
        Text(instruction.Property(row => row.PayeeName), 280);
        Text(instruction.Property(row => row.PayeeAccount), 68);
        Text(instruction.Property(row => row.Reference), 280);
        Text(instruction.Property(row => row.ReturnOf), 35);
        Text(instruction.Property(row => row.ReturnOfBooking), 35);
        instruction.Property(row => row.ReceivedAt).AsInstant();
    }

    // The foreign keys are in the model too, so that one save writes a row before the rows that name it.
    private static void Booking(EntityTypeBuilder<BookingRecord> booking)
    {
        booking.ToTable("Booking", Schema);
        booking.HasKey(row => row.BookingReference);
        Text(booking.Property(row => row.BookingReference), 35);
        Text(booking.Property(row => row.PaymentId), 35);
        Text(booking.Property(row => row.InwardPaymentId), 35);
        Text(booking.Property(row => row.Direction), 6);
        booking.Property(row => row.RecordedAt).AsInstant();
        booking.HasOne<PaymentInstructionRecord>().WithMany().HasForeignKey(row => row.PaymentId).OnDelete(DeleteBehavior.NoAction);
        booking.HasOne<InwardPaymentRecord>().WithMany().HasForeignKey(row => row.InwardPaymentId).OnDelete(DeleteBehavior.NoAction);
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
        state.HasOne<SettlementWindowRecord>().WithMany().HasForeignKey(row => row.WindowNumber).OnDelete(DeleteBehavior.NoAction);
    }

    private static void Window(EntityTypeBuilder<SettlementWindowRecord> window)
    {
        window.ToTable("SettlementWindow", Schema);
        window.HasKey(row => row.WindowNumber);
        window.Property(row => row.WindowNumber).ValueGeneratedOnAdd();
        Text(window.Property(row => row.RequestId), 35);
        Text(window.Property(row => row.RequestedBy), 35);
        window.Property(row => row.RequestedAt).AsInstant();
        Text(window.Property(row => row.State), 10);
        window.Property(row => row.CutOffAt).AsInstant();
        window.Property(row => row.SettledAt).AsInstant();
    }

    private static void InwardPayment(EntityTypeBuilder<InwardPaymentRecord> payment)
    {
        payment.ToTable("InwardPayment", Schema);
        payment.HasKey(row => row.InwardPaymentId);
        Text(payment.Property(row => row.InwardPaymentId), 35);
        Text(payment.Property(row => row.RequestId), 35);
        Text(payment.Property(row => row.AccountNumber), 19);
        payment.Property(row => row.Currency).AsCurrency();
        payment.Amount("Amount", "_amount", nameof(InwardPaymentRecord.Currency));
        Text(payment.Property(row => row.PayerName), 280);
        Text(payment.Property(row => row.PayerAccount), 68);
        Text(payment.Property(row => row.Reference), 280);
        Text(payment.Property(row => row.InjectedBy), 35);
        payment.Property(row => row.InjectedAt).AsInstant();
    }

    private static void Return(EntityTypeBuilder<OutwardReturnRecord> returned)
    {
        returned.ToTable("OutwardReturn", Schema);
        returned.HasKey(row => row.PaymentId);
        Text(returned.Property(row => row.PaymentId), 35);
        Text(returned.Property(row => row.RequestId), 35);
        Text(returned.Property(row => row.ReturnReason), 4);
        Text(returned.Property(row => row.RequestedBy), 35);
        returned.Property(row => row.RequestedAt).AsInstant();
        returned.HasOne<PaymentInstructionRecord>().WithOne().HasForeignKey<OutwardReturnRecord>(row => row.PaymentId).OnDelete(DeleteBehavior.NoAction);
    }

    private static void ClearingBooking(EntityTypeBuilder<ClearingBookingRecord> clearing)
    {
        clearing.ToTable("ClearingBooking", Schema);
        clearing.HasKey(row => row.BookingReference);
        Text(clearing.Property(row => row.BookingReference), 35);
        Text(clearing.Property(row => row.State), 10);
        clearing.Property(row => row.Since).AsInstant();
        Text(clearing.Property(row => row.RefusalReason), 20);
        clearing.HasOne<BookingRecord>().WithOne().HasForeignKey<ClearingBookingRecord>(row => row.BookingReference).OnDelete(DeleteBehavior.NoAction);
        clearing.HasOne<SettlementWindowRecord>().WithMany().HasForeignKey(row => row.WindowNumber).OnDelete(DeleteBehavior.NoAction);
    }

    private static void Recall(EntityTypeBuilder<RecallRecord> recall)
    {
        recall.ToTable("Recall", Schema);
        recall.HasKey(row => row.InwardPaymentId);
        Text(recall.Property(row => row.InwardPaymentId), 35);
        Text(recall.Property(row => row.RequestId), 35);
        Text(recall.Property(row => row.RequestedBy), 35);
        recall.Property(row => row.RequestedAt).AsInstant();
        recall.HasOne<InwardPaymentRecord>().WithOne().HasForeignKey<RecallRecord>(row => row.InwardPaymentId).OnDelete(DeleteBehavior.NoAction);
    }

    private static void ReturnDebit(EntityTypeBuilder<ReturnDebitRecord> debit)
    {
        debit.ToTable("ReturnDebit", Schema);
        debit.HasKey(row => row.BookingReference);
        Text(debit.Property(row => row.BookingReference), 35);
        Text(debit.Property(row => row.InwardPaymentId), 35);
        Text(debit.Property(row => row.State), 10);
        debit.Property(row => row.Since).AsInstant();
        Text(debit.Property(row => row.RefusalReason), 20);
        debit.HasOne<BookingRecord>().WithOne().HasForeignKey<ReturnDebitRecord>(row => row.BookingReference).OnDelete(DeleteBehavior.NoAction);
        debit.HasOne<InwardPaymentRecord>().WithMany().HasForeignKey(row => row.InwardPaymentId).OnDelete(DeleteBehavior.NoAction);
    }

    private static void BookingWait(EntityTypeBuilder<BookingWaitRecord> wait)
    {
        wait.ToTable("BookingWait", Schema);
        wait.HasKey(row => row.BookingReference);
        Text(wait.Property(row => row.BookingReference), 35);
        wait.Property(row => row.LastAt).AsInstant();
        Text(wait.Property(row => row.LastReason), 800);
        wait.HasOne<BookingRecord>().WithOne().HasForeignKey<BookingWaitRecord>(row => row.BookingReference).OnDelete(DeleteBehavior.NoAction);
    }

    /// <summary>A text column: nvarchar of its length, matched exactly in the binary collation.</summary>
    private static void Text<T>(PropertyBuilder<T> property, int length) =>
        property.HasMaxLength(length).IsUnicode().UseCollation(Columns.BinaryCollation);
}
