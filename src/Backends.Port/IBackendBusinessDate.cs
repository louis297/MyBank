using MyBank.Backends.Port.Domain;

namespace MyBank.Backends.Port;

/// <summary>The reading side of the port for the backend's current business date (CH2 R24 and R25).</summary>
public interface IBackendBusinessDate
{
    Task<BusinessDateAnswer> CurrentBusinessDate(CancellationToken cancellationToken);
}
