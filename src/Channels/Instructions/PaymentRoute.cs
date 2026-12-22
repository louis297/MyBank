namespace MyBank.Channels.Instructions;

/// <summary>The payment route (CH4 R2): POST /v1/accounts/{accountNumber}/payment-instructions, the operation sendPaymentInstruction.</summary>
public static class PaymentRoute
{
    public static ContractRoute SendPaymentInstruction { get; } = new(
        "POST", "/v1/accounts/{accountNumber}/payment-instructions", [], (_, _) => throw new NotImplementedException());
}
