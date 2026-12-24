using MyBank.Core.Accounts.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Reads;

/// <summary>An account freeze that is in place (CL5 R18). The request id of its placing is told to nobody.</summary>
/// <param name="Id">Its account freeze id.</param>
/// <param name="Blocks">What it blocks.</param>
/// <param name="Reason">Why it was placed, in the words of who asked.</param>
/// <param name="PlacedOn">The business date on which it was placed.</param>
/// <param name="PlacedBy">The name of who placed it.</param>
/// <param name="PlacedAt">The system time at which it was placed.</param>
public sealed record AccountFreeze(AccountFreezeId Id, FreezeBlocks Blocks, StatedReason Reason, BusinessDate PlacedOn, string PlacedBy, DateTimeOffset PlacedAt);
