using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>What an operator says of a GL account when it is opened (CL3 R8 and R9). None of the four ever changes.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Type">Its type, which says the side that raises its balance.</param>
/// <param name="Currency">Its currency: every line against it is in this one.</param>
/// <param name="HasSubledger">Whether accounts stand under it.</param>
public sealed record GlAccountContent(GlAccountName Name, GlAccountType Type, Currency Currency, bool HasSubledger);
