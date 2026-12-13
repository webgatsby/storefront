namespace Storefront.Contracts.Events;

public sealed record PaymentSucceeded(Guid OrderId, Guid PaymentId, decimal Amount, string Currency, DateTimeOffset OccurredAt);

public sealed record PaymentFailed(Guid OrderId, string Reason, DateTimeOffset OccurredAt);

public sealed record PaymentRefunded(Guid OrderId, Guid PaymentId, DateTimeOffset OccurredAt);
