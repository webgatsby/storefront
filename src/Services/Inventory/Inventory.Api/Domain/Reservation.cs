namespace Inventory.Api.Domain;

public enum ReservationStatus
{
    Active,
    Confirmed,
    Released,
    Expired,
}

public sealed class Reservation
{
    private Reservation()
    {
    }

    public Guid OrderId { get; private set; }

    public ReservationStatus Status { get; private set; }

    public List<ReservationLine> Lines { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Reservation Create(Guid orderId, IEnumerable<ReservationLine> lines, DateTimeOffset now, TimeSpan ttl) =>
        new()
        {
            OrderId = orderId,
            Status = ReservationStatus.Active,
            Lines = [.. lines],
            CreatedAt = now,
            ExpiresAt = now + ttl,
            UpdatedAt = now,
        };

    public void MarkAs(ReservationStatus status, DateTimeOffset now)
    {
        Status = status;
        UpdatedAt = now;
    }
}

public sealed class ReservationLine
{
    public Guid ProductId { get; set; }

    public int Quantity { get; set; }
}
