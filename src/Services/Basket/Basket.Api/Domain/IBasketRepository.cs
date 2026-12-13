namespace Basket.Api.Domain;

public interface IBasketRepository
{
    Task<CustomerBasket> GetAsync(Guid buyerId, CancellationToken cancellationToken);

    Task SaveAsync(CustomerBasket basket, CancellationToken cancellationToken);

    Task DeleteAsync(Guid buyerId, CancellationToken cancellationToken);
}
