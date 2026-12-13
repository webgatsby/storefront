namespace Storefront.ServiceDefaults;

public static class Telemetry
{
    /// <summary>Meter for business metrics emitted by Storefront services (orders placed, payments failed...).</summary>
    public const string StorefrontMeter = "Storefront";

    internal const string WolverineActivitySource = "Wolverine";
    internal const string WolverineMeter = "Wolverine:*";
}
