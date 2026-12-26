namespace MyBank.Core.Accounts.Domain;

/// <summary>What a customer is (CL2 R5). In CL nothing decides by it. The tax of its interest does (PE4 R10).</summary>
public enum CustomerKind
{
    Person,
    Organisation,
}
