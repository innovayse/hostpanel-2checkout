using System.Net;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Infrastructure;

/// <summary>The API client's two single calls: reading one order by its reference number and the credentials
/// probe.</summary>
public sealed class TwoCheckoutApiClientOrderTests
{
    /// <summary>The path of the sample order read by its reference number.</summary>
    private const string OrderPath = TwoCheckoutSamples.OrdersPath + TwoCheckoutSamples.RefNo + "/";

    /// <summary>Builds a client over a fake handler.</summary>
    /// <param name="handler">The fake 2Checkout.</param>
    /// <returns>The client.</returns>
    private static TwoCheckoutApiClient Client(FakeHttpMessageHandler handler)
    {
        return new TwoCheckoutApiClient(
            new HttpClient(handler),
            new TwoCheckoutClientOptions(GatewayHarness.MerchantCode, GatewayHarness.SecretKey),
            new FixedTimeProvider(GatewayHarness.Now),
            NullLogger.Instance);
    }

    /// <summary>One order is read from its own path and mapped like an order of the search.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrder_ReadsTheOrderByItsReferenceNumber()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, OrderPath, HttpStatusCode.OK, TwoCheckoutSamples.Order());

        var order = await Client(handler).GetOrderAsync(TwoCheckoutSamples.RefNo, CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal(OrderPath, sent.Path);
        Assert.Equal(string.Empty, sent.Query);
        Assert.Contains("X-Avangate-Authentication", sent.Headers.Keys);
        var expected = new TwoCheckoutOrder(
            "999001", TwoCheckoutSamples.Reference, "COMPLETE", "TESTMERCH", "usd", 10.50m, true);
        Assert.Equal(expected, order);
    }

    /// <summary>A reference number 2Checkout does not know is no order, not a failure.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrder_UnknownReferenceNumber_IsNull()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, OrderPath, HttpStatusCode.NotFound, TwoCheckoutSamples.Error("NOT_FOUND", "x"));

        var order = await Client(handler).GetOrderAsync(TwoCheckoutSamples.RefNo, CancellationToken.None);

        Assert.Null(order);
    }

    /// <summary>Any other refusal is raised, with no response text in it.</summary>
    /// <param name="httpStatus">The status 2Checkout answers.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(401)]
    [InlineData(500)]
    public async Task GetOrder_OtherRefusal_IsRaisedWithoutTheBody(int httpStatus)
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get, OrderPath, (HttpStatusCode)httpStatus, TwoCheckoutSamples.Error("DENIED", "secret text"));

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(
            () => Client(handler).GetOrderAsync(TwoCheckoutSamples.RefNo, CancellationToken.None));

        Assert.Equal(TwoCheckoutFailureKind.Refused, ex.Kind);
        Assert.Equal((HttpStatusCode)httpStatus, ex.HttpStatus);
        Assert.DoesNotContain("secret text", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>An answer that is not an order is raised as unreadable.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetOrder_AnswerThatIsNotJson_IsUnreadable()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, OrderPath, HttpStatusCode.OK, "<html>no</html>");

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(
            () => Client(handler).GetOrderAsync(TwoCheckoutSamples.RefNo, CancellationToken.None));

        Assert.Equal(TwoCheckoutFailureKind.UnreadableAnswer, ex.Kind);
    }

    /// <summary>The credentials probe asks for one order and accepts a list.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CheckCredentials_AcceptedCredentials_AsksForOneOrder()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, TwoCheckoutSamples.List());

        await Client(handler).CheckCredentialsAsync(CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal("?Limit=1", sent.Query);
    }

    /// <summary>A refusal of the credentials is raised as a refusal with the status.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CheckCredentials_RefusedCredentials_AreRaised()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(
            HttpMethod.Get,
            TwoCheckoutSamples.OrdersPath,
            HttpStatusCode.Unauthorized,
            TwoCheckoutSamples.Error("AUTHENTICATION_ERROR", "x"));

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(
            () => Client(handler).CheckCredentialsAsync(CancellationToken.None));

        Assert.Equal(TwoCheckoutFailureKind.Refused, ex.Kind);
        Assert.Equal(HttpStatusCode.Unauthorized, ex.HttpStatus);
    }

    /// <summary>An answer without an order list is not taken for accepted credentials.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CheckCredentials_AnswerWithoutAnOrderList_IsUnreadable()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, "{}");

        var ex = await Assert.ThrowsAsync<TwoCheckoutApiException>(
            () => Client(handler).CheckCredentialsAsync(CancellationToken.None));

        Assert.Equal(TwoCheckoutFailureKind.UnreadableAnswer, ex.Kind);
    }
}
