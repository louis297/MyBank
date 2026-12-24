namespace MyBank.Core.Accounts.Domain;

/// <summary>What is said of a customer when it is opened (CL2 R7), and what a repeat is compared by. Neither ever changes.</summary>
/// <param name="Kind">Its kind.</param>
/// <param name="Name">Its name.</param>
public sealed record CustomerContent(CustomerKind Kind, CustomerName Name);
