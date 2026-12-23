namespace MyBank.Payments.Domain;

/// <summary>The states of an instruction (CH4 R23, CH5 R13).</summary>
public enum InstructionState
{
    /// <summary>It is recorded, and has no answer.</summary>
    Received,

    /// <summary>It was answered accepted: the account is debited.</summary>
    Accepted,

    /// <summary>It was answered rejected.</summary>
    Rejected,

    /// <summary>A settlement window took it: it has left the bank.</summary>
    Sent,

    /// <summary>It came back, and the credit that sends it back is booked.</summary>
    Returned,
}

/// <summary>The states of a clearing booking (CH5 R13, CH10 R13).</summary>
public enum ClearingBookingState
{
    /// <summary>It waits for a window.</summary>
    Waiting,

    /// <summary>It is in the batch of a window, and the backend has not made it yet.</summary>
    Settling,

    /// <summary>The backend has made it.</summary>
    Booked,

    /// <summary>The backend refused it, and it is never asked for again.</summary>
    Refused,
}

/// <summary>The states of a settlement window (CH5 R13).</summary>
public enum WindowState
{
    /// <summary>An operator asked for it.</summary>
    Requested,

    /// <summary>It is cut off, and has its batch.</summary>
    Settling,

    /// <summary>Every credit of its batch is booked.</summary>
    Settled,
}

/// <summary>The states of a return debit, a booking that would send an inward payment back (CH6 R14).</summary>
public enum ReturnDebitState
{
    /// <summary>A backend is asked for it, or is to be.</summary>
    Asking,

    /// <summary>The backend has made it: the inward payment has gone back.</summary>
    Booked,

    /// <summary>The backend refused it. Another may be asked for.</summary>
    Refused,
}

/// <summary>Which state may follow which (CH5 R13, CH6 R14). None ever goes back.</summary>
public static class ClearingStates
{
    public static bool MayFollow(InstructionState from, InstructionState to) => (from, to) is
        (InstructionState.Received, InstructionState.Accepted or InstructionState.Rejected)
        or (InstructionState.Accepted, InstructionState.Sent)
        or (InstructionState.Sent, InstructionState.Returned);

    /// <summary>Whether a payment that was sent may come back: that of a payment instruction may, and that of a return instruction never (CH6 R19).</summary>
    public static bool MayComeBack(Instruction instruction) => instruction is not ReturnInstruction;

    public static bool MayFollow(ClearingBookingState from, ClearingBookingState to) => (from, to) is
        (ClearingBookingState.Waiting, ClearingBookingState.Settling)
        or (ClearingBookingState.Settling, ClearingBookingState.Booked or ClearingBookingState.Refused);

    public static bool MayFollow(WindowState from, WindowState to) => (from, to) is
        (WindowState.Requested, WindowState.Settling)
        or (WindowState.Settling, WindowState.Settled);

    public static bool MayFollow(ReturnDebitState from, ReturnDebitState to) => (from, to) is
        (ReturnDebitState.Asking, ReturnDebitState.Booked or ReturnDebitState.Refused);
}
