using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Application;

/// <summary>
/// Charging in more than one currency (the <c>additional_currencies</c> setting and the currency of the instruction),
/// and reporting a payment that was seen paid and was later taken back as reversed.
/// </summary>
public sealed class TwoCheckoutMultiCurrencyTests
{
    /// <summary>The numeric code of the euro.</summary>
    private const string Euro = "978";

    /// <summary>Builds a harness that charges in dollars and in the given further currencies.</summary>
    /// <param name="additional">The <c>additional_currencies</c> setting.</param>
    /// <returns>The harness.</returns>
    private static GatewayHarness Charging(string? additional)
    {
        return new GatewayHarness(new Dictionary<string, string?>
        {
            [TwoCheckoutConfigKeys.AdditionalCurrencies] = additional,
        });
    }

    /// <summary>Builds the instruction of the sample payment in a currency.</summary>
    /// <param name="currency">The numeric currency code, or <see langword="null"/> for an older host.</param>
    /// <returns>The instruction.</returns>
    private static PaymentInstruction InstructionIn(string? currency)
    {
        return TwoCheckoutSamples.Instruction() with { Currency = currency };
    }

    /// <summary>Splits a link into its decoded parameters.</summary>
    /// <param name="url">The link.</param>
    /// <returns>The parameter names and decoded values.</returns>
    private static Dictionary<string, string> Parameters(string url)
    {
        var query = url[(url.IndexOf('?', StringComparison.Ordinal) + 1)..];
        return query.Split('&')
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(parts => Uri.UnescapeDataString(parts[0]), parts => Uri.UnescapeDataString(parts[1]));
    }

    /// <summary>The default currency is accepted and a listed one too; others and unlisted ones are not.</summary>
    [Fact]
    public void AcceptsCurrency_AcceptsTheDefaultAndTheListedCurrencies()
    {
        var gateway = Charging("EUR, gbp").Gateway;

        Assert.True(gateway.AcceptsCurrency("840"));
        Assert.True(gateway.AcceptsCurrency(Euro));
        Assert.True(gateway.AcceptsCurrency("826"));
        Assert.False(gateway.AcceptsCurrency("392"));
    }

    /// <summary>With no additional currency the plugin charges in the one configured currency, as before.</summary>
    [Fact]
    public void AcceptsCurrency_NothingListed_AcceptsOnlyTheDefault()
    {
        var gateway = Charging(null).Gateway;

        Assert.True(gateway.AcceptsCurrency("840"));
        Assert.False(gateway.AcceptsCurrency(Euro));
    }

    /// <summary>An unknown entry in the list is refused like a wrong value, not skipped.</summary>
    [Fact]
    public void AcceptsCurrency_UnknownEntry_Throws()
    {
        var gateway = Charging("EUR, ABC").Gateway;

        var failure = Assert.Throws<InvalidOperationException>(() => gateway.AcceptsCurrency("840"));

        Assert.Contains("ABC", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>An invoice in a listed currency gets a link in that currency with the amount in its units.</summary>
    [Fact]
    public async Task CreatePayment_ListedCurrency_ChargesInThatCurrency()
    {
        var harness = Charging("EUR");

        var session = await harness.Gateway.CreatePaymentAsync(InstructionIn(Euro), CancellationToken.None);

        var parameters = Parameters(session.RedirectUrl);
        Assert.Equal("EUR", parameters["currency"]);
        Assert.Equal("10.50", parameters["price"]);
    }

    /// <summary>A host older than 3.19.0 sends no currency, and the payment is charged in the configured one.</summary>
    [Fact]
    public async Task CreatePayment_NoCurrency_ChargesInTheConfiguredCurrency()
    {
        var harness = Charging("EUR");

        var session = await harness.Gateway.CreatePaymentAsync(InstructionIn(null), CancellationToken.None);

        Assert.Equal("USD", Parameters(session.RedirectUrl)["currency"]);
    }

    /// <summary>A currency the plugin is not set up to charge in is refused, and no link is built.</summary>
    [Fact]
    public async Task CreatePayment_UnlistedCurrency_Throws()
    {
        var harness = Charging(null);

        await Assert.ThrowsAsync<ArgumentException>(
            () => harness.Gateway.CreatePaymentAsync(InstructionIn(Euro), CancellationToken.None));
    }

    /// <summary>A complete order in a listed currency is paid and reports its own currency to the host.</summary>
    [Fact]
    public async Task GetStatus_OrderInListedCurrency_IsPaidInThatCurrency()
    {
        var harness = Charging("EUR");
        var order = TwoCheckoutSamples.Order(currency: "eur");
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, TwoCheckoutSamples.List(order));

        var status = await harness.Gateway.GetStatusAsync(TwoCheckoutSamples.Reference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
        Assert.Equal(Euro, status.Currency);
        Assert.Equal(1050, status.AmountMinor);
    }

    /// <summary>A complete order in a currency that is not accepted is not trusted as a payment.</summary>
    [Fact]
    public async Task GetStatus_OrderInUnlistedCurrency_StaysPending()
    {
        var harness = Charging(null);
        var order = TwoCheckoutSamples.Order(currency: "eur");
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, TwoCheckoutSamples.List(order));

        var status = await harness.Gateway.GetStatusAsync(TwoCheckoutSamples.Reference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Pending, status.State);
    }

    /// <summary>A refund goes against an order in the currency the host names, in that currency's units.</summary>
    [Fact]
    public async Task Refund_OrderInTheInstructionCurrency_IsRefunded()
    {
        var harness = Charging("EUR");
        var order = TwoCheckoutSamples.Order(currency: "eur");
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, TwoCheckoutSamples.List(order));
        harness.Handler.Reply(HttpMethod.Post, TwoCheckoutSamples.RefundPath(TwoCheckoutSamples.RefNo), HttpStatusCode.OK, "true");
        var instruction = new RefundInstruction(TwoCheckoutSamples.Reference, 525, "refund-eur", 0) { Currency = Euro };

        var reference = await harness.Gateway.RefundAsync(instruction, CancellationToken.None);

        Assert.Equal("999001-refund-eur", reference);
        Assert.Contains(harness.Handler.Requests, r => r.Method == HttpMethod.Post && r.Body.Contains("5.25", StringComparison.Ordinal));
    }

    /// <summary>A refund whose currency differs from the order's is refused and nothing is posted.</summary>
    [Fact]
    public async Task Refund_OrderInAnotherCurrencyThanTheInstruction_IsRefused()
    {
        var harness = Charging("EUR");
        var order = TwoCheckoutSamples.Order(currency: "usd");
        harness.Handler.Reply(HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, TwoCheckoutSamples.List(order));
        var instruction = new RefundInstruction(TwoCheckoutSamples.Reference, 525, "refund-x", 0) { Currency = Euro };

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.RefundAsync(instruction, CancellationToken.None));

        Assert.DoesNotContain(harness.Handler.Requests, r => r.Method == HttpMethod.Post);
    }

    /// <summary>A payment seen paid whose order is later reversed is reported as reversed, once the order says so.</summary>
    [Fact]
    public async Task GetStatus_PaidThenReversed_IsReversed()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get, TwoCheckoutSamples.OrdersPath, HttpStatusCode.OK, TwoCheckoutSamples.List(TwoCheckoutSamples.Order()));
        var first = await harness.Gateway.GetStatusAsync(TwoCheckoutSamples.Reference, CancellationToken.None);
        harness.Handler.Reply(
            HttpMethod.Get,
            TwoCheckoutSamples.OrdersPath,
            HttpStatusCode.OK,
            TwoCheckoutSamples.List(TwoCheckoutSamples.Order(status: "REVERSED")));

        var second = await harness.Gateway.GetStatusAsync(TwoCheckoutSamples.Reference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, first.State);
        Assert.Equal(GatewayPaymentState.Reversed, second.State);
        Assert.Equal("REVERSED", second.RawStatus);
        Assert.Null(second.TransactionId);
    }

    /// <summary>A payment never seen paid whose order is reversed stays declined: nothing was confirmed to take back.</summary>
    [Fact]
    public async Task GetStatus_ReversedWithoutAnEarlierPaid_IsDeclined()
    {
        var harness = new GatewayHarness();
        harness.Handler.Reply(
            HttpMethod.Get,
            TwoCheckoutSamples.OrdersPath,
            HttpStatusCode.OK,
            TwoCheckoutSamples.List(TwoCheckoutSamples.Order(status: "REVERSED")));

        var status = await harness.Gateway.GetStatusAsync(TwoCheckoutSamples.Reference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Declined, status.State);
    }
}
