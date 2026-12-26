using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Interest.Protection.Domain;

namespace MyBank.Core.Interest.Protection;

/// <summary>What <see cref="InterestComposition"/> adds of the protection of deposits (PE7 R11).</summary>
internal static class ProtectionComposition
{
    /// <summary>Adds the one protection rule that the core has, which is that of New Zealand's Depositor Compensation Scheme.</summary>
    public static IServiceCollection AddProtection(this IServiceCollection services) => services.AddSingleton<IProtectionRule, DepositorCompensationScheme>();
}
