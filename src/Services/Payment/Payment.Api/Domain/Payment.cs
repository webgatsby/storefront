namespace Payment.Api.Domain;

public enum PaymentStatus
{
    Captured,
    Declined,
    Refunded,
}

public sealed class Payment
{
    private Payment()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>At most one payment per order: enforced by a unique index.</summary>
    public Guid OrderId { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    public PaymentStatus Status { get; private set; }

    public string? ProviderReference { get; private set; }

    public string? FailureReason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Payment Captured(Guid orderId, decimal amount, string currency, string providerReference, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            OrderId = orderId,
            Amount = amount,
            Currency = currency,
            Status = PaymentStatus.Captured,
            ProviderReference = providerReference,
            CreatedAt = now,
            UpdatedAt = now,
        };

    public static Payment Declined(Guid orderId, decimal amount, string currency, string reason, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            OrderId = orderId,
            Amount = amount,
            Currency = currency,
            Status = PaymentStatus.Declined,
            FailureReason = reason,
            CreatedAt = now,
            UpdatedAt = now,
        };

    public void MarkRefunded(DateTimeOffset now)
    {
        Status = PaymentStatus.Refunded;
        UpdatedAt = now;
    }
}
