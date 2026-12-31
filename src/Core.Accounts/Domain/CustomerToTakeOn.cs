namespace MyBank.Core.Accounts.Domain;

/// <summary>A customer that was kept elsewhere before, as a load brings it (MG3 R13).</summary>
/// <param name="Number">The customer number that it had, and keeps.</param>
/// <param name="Content">Its kind and its name.</param>
public sealed record CustomerToTakeOn(CustomerNumber Number, CustomerContent Content);
