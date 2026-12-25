using MyBank.Core.Products.Domain;

namespace MyBank.Core.Accounts.Domain;

/// <summary>What is said of an account when it is opened (CL2 R12, PE1 R17), and what a repeat is compared by. Neither ever changes.</summary>
/// <param name="Customer">Its customer.</param>
/// <param name="Product">The product that it runs under, which gives it its currency and the GL account that it stands under.</param>
public sealed record AccountContent(CustomerNumber Customer, ProductCode Product);
