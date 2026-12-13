namespace Ordering.Domain.Orders;

public sealed record Address(string Recipient, string Street, string City, string PostalCode, string Country);
