using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Payment.Api.Data;
using Payment.Api.Domain;
using Storefront.Contracts.Events;
using Storefront.Testing;
using Wolverine.Tracking;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace Payment.Api.Tests;

public sealed class PaymentFactory(PostgresFixture postgres) : ServiceFactory<Program>(postgres, "payment-db")
{
    protected override IDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["PaymentGateway:DeclineAmountsAbove"] = "500",
        ["PaymentGateway:Latency"] = "00:00:00",
    };
}

public sealed class PaymentHandlerTests(PaymentFactory factory) : IClassFixture<PaymentFactory>
{
    [Fact]
    public async Task Captures_payment_within_the_limit()
    {
        var request = Request(120m);

        var session = await factory.Host.InvokeMessageAndWaitAsync(request);

        var succeeded = session.Sent.SingleMessage<PaymentSucceeded>();
        succeeded.Amount.ShouldBe(120m);
        (await PaymentsForAsync(request.OrderId)).ShouldHaveSingleItem().Status.ShouldBe(PaymentStatus.Captured);
    }

    [Fact]
    public async Task Declines_payment_above_the_limit()
    {
        var session = await factory.Host.InvokeMessageAndWaitAsync(Request(900m));

        session.Sent.SingleMessage<PaymentFailed>().Reason.ShouldContain("limit");
    }

    [Fact]
    public async Task Redelivered_request_repeats_the_outcome_without_charging_twice()
    {
        var request = Request(80m);
        var first = await factory.Host.InvokeMessageAndWaitAsync(request);

        var second = await factory.Host.InvokeMessageAndWaitAsync(request);

        second.Sent.SingleMessage<PaymentSucceeded>().PaymentId.ShouldBe(first.Sent.SingleMessage<PaymentSucceeded>().PaymentId);
        (await PaymentsForAsync(request.OrderId)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Refund_marks_the_payment_refunded_once()
    {
        var request = Request(60m);
        var paymentId = (await factory.Host.InvokeMessageAndWaitAsync(request)).Sent.SingleMessage<PaymentSucceeded>().PaymentId;
        var refund = new RefundRequested(request.OrderId, paymentId, "Order cancelled", DateTimeOffset.UtcNow);

        var first = await factory.Host.InvokeMessageAndWaitAsync(refund);
        var second = await factory.Host.InvokeMessageAndWaitAsync(refund);

        first.Sent.SingleMessage<PaymentRefunded>().PaymentId.ShouldBe(paymentId);
        second.Sent.MessagesOf<PaymentRefunded>().ShouldBeEmpty();
        (await PaymentsForAsync(request.OrderId)).Single().Status.ShouldBe(PaymentStatus.Refunded);
    }

    private static PaymentRequested Request(decimal amount) => new(Guid.NewGuid(), Guid.NewGuid(), amount, "USD", DateTimeOffset.UtcNow);

    private async Task<List<Domain.Payment>> PaymentsForAsync(Guid orderId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PaymentDbContext>().Payments
            .AsNoTracking().Where(p => p.OrderId == orderId).ToListAsync(TestContext.Current.CancellationToken);
    }
}
