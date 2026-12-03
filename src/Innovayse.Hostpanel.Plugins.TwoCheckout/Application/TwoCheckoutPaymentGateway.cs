using System.Net;
using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Lifecycle;
using Hostpanel.Sdk.Plugins.Payment;
using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Exceptions;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain.Enums;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Application;

/// <summary>
/// 2Checkout (Verifone) payment gateway plugin, published by Innovayse. A payment is a signed hosted ConvertPlus buy
/// link the payer pays on 2Checkout's own checkout; the link carries the host's order number as its external reference,
/// which is the gateway order id. The plugin reads the orders under that reference when the host asks for the status,
/// and refunds a completed order on request. Payments settle through the host's reading of the status. The one callback
/// route, 2Checkout's Instant Payment Notification, only asks the host to read an order sooner: it never settles a
/// payment. The plugin does not implement <see cref="IPaymentCancelPlugin"/>: a link nobody pays creates no order and
/// needs no call. It implements <see cref="IPluginStatus"/> so the admin's Test Connection makes a real authenticated
/// call. The refund flow, the search for the order of a payment and the notification are their own services; this class
/// reads the settings, builds the client and delegates. Configured from the admin Integrations page through the
/// <c>integration:2checkout:*</c> settings.
/// </summary>
public sealed class TwoCheckoutPaymentGateway : PaymentGatewayBase, IPaymentPlugin, IPluginStatus, IPluginEndpoints
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "2checkout";

    /// <summary>The refund reason used until an administrator names one of the account.</summary>
    private const string DefaultRefundReason = "Other";

    /// <summary>The problem code of a call that is not a callback, which the plugin does not serve.</summary>
    private const string CallbackOnlyCode = "twocheckout_callback_only";

    /// <summary>The <c>mode</c> setting value that selects test orders.</summary>
    private const string TestModeName = "test";

    /// <summary>The <c>mode</c> setting value that selects real orders.</summary>
    private const string LiveModeName = "live";

    /// <summary>Structured logger, also passed through to the API client.</summary>
    private readonly ILogger<TwoCheckoutPaymentGateway> _logger;

    /// <summary>HTTP client used for every call to 2Checkout.</summary>
    private readonly HttpClient _http;

    /// <summary>Finds the order a payment stands on, for the status read.</summary>
    private readonly TwoCheckoutPaidOrders _paidOrders;

    /// <summary>The refund flow, with its records in the plugin's own storage.</summary>
    private readonly TwoCheckoutRefunds _refunds;

    /// <summary>Answers 2Checkout's Instant Payment Notification.</summary>
    private readonly TwoCheckoutIpnEndpoint _ipn;

    /// <summary>Gives the current time to the API client.</summary>
    private readonly TimeProvider _time;

    /// <summary>Initializes the gateway; called by the plugin activator through its public constructor.</summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClientFactory">Factory for the outbound HTTP client.</param>
    /// <param name="store">The plugin-wide store the host provides.</param>
    public TwoCheckoutPaymentGateway(
        IConfiguration configuration,
        ILogger<TwoCheckoutPaymentGateway> logger,
        IHttpClientFactory httpClientFactory,
        IPluginStore store)
        : this(configuration, logger, httpClientFactory.CreateClient(PluginId), store, TimeProvider.System)
    {
    }

    /// <summary>
    /// Test seam: initializes the gateway with an explicit HTTP client and clock. Internal on purpose, so the activator
    /// only ever sees the factory constructor, because a bare <see cref="HttpClient"/> is not registered for injection.
    /// </summary>
    /// <param name="configuration">Composed configuration carrying the integration settings.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="httpClient">HTTP client used for 2Checkout calls.</param>
    /// <param name="store">The store that keeps the record of every refund and the order of every paid payment.</param>
    /// <param name="time">Gives the current time.</param>
    internal TwoCheckoutPaymentGateway(
        IConfiguration configuration,
        ILogger<TwoCheckoutPaymentGateway> logger,
        HttpClient httpClient,
        IPluginStore store,
        TimeProvider time)
        : base(PluginId, configuration, logger)
    {
        _logger = logger;
        _http = httpClient;
        _time = time;
        _paidOrders = new TwoCheckoutPaidOrders(new TwoCheckoutOrderLedger(store), logger);
        _refunds = new TwoCheckoutRefunds(new TwoCheckoutRefundRecords(store), _paidOrders, logger);
        _ipn = new TwoCheckoutIpnEndpoint(time, logger);
    }

    /// <inheritdoc/>
    public string CurrencyCode => ConfiguredCurrency().Numeric;

    /// <inheritdoc/>
    /// <remarks>
    /// The plugin charges in the <c>currency</c> setting and in each currency of the <c>additional_currencies</c>
    /// setting. The operator lists only currencies the 2Checkout account takes for checkout.
    /// </remarks>
    /// <exception cref="InvalidOperationException">A currency setting is empty or names an unknown currency.</exception>
    public bool AcceptsCurrency(string currencyNumeric)
    {
        return AcceptedCurrencies().Any(c => string.Equals(c.Numeric, currencyNumeric, StringComparison.Ordinal));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The payer's e-mail address, name, phone number, billing country and the language are put in the link as
    /// conveniences when they are usable; none is part of the signature, because 2Checkout does not sign them.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="instruction"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The return address is not an absolute https address, the order number cannot become an external reference, or
    /// the currency of the instruction is not one the plugin charges in.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A setting needed to sign the link is missing or not understood.
    /// </exception>
    public Task<PaymentSession> CreatePaymentAsync(PaymentInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);

        // https only: the payer is sent back to this address, so it must not travel in clear.
        var validReturn = Uri.TryCreate(instruction.ReturnUrl, UriKind.Absolute, out var returnUri)
            && returnUri.Scheme == Uri.UriSchemeHttps;
        if (!validReturn)
        {
            throw new ArgumentException("The return URL must be an absolute https address.", nameof(instruction));
        }

        var reference = TwoCheckoutIdentifiers.ExternalReferenceFor(instruction.OrderNumber);
        var link = new TwoCheckoutBuyLink(
            ConfiguredMerchantCode(),
            ChargeCurrency(instruction),
            instruction.AmountMinor,
            TwoCheckoutProductNames.For(instruction.Description, instruction.OrderNumber),
            reference,
            instruction.ReturnUrl,
            ConfiguredMode(),
            instruction.PayerEmail,
            instruction.Language,
            instruction.PayerName,
            instruction.PayerPhone,
            instruction.BillingCountry);
        var address = TwoCheckoutBuyLinks.Create(link, Require(TwoCheckoutConfigKeys.SecretWord));

        // The link is built and signed here, so no call is made: the order does not exist until the payer pays.
        return Task.FromResult(new PaymentSession(reference, address));
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><paramref name="gatewayOrderId"/> is null, empty or white space.</exception>
    /// <exception cref="InvalidOperationException">A setting is missing or not understood.</exception>
    /// <exception cref="TwoCheckoutApiException">
    /// 2Checkout refused the call or could not be reached; the host asks again.
    /// </exception>
    public async Task<GatewayPaymentStatus> GetStatusAsync(string gatewayOrderId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);

        var reading = await _paidOrders.ReadAsync(CreateClient(), Expect(gatewayOrderId, AcceptedCurrencies()), ct);
        if (reading.PaidAnswerUnusable)
        {
            _logger.LogWarning(
                "2Checkout reports a complete order for {Reference}, but it does not check out (reference, merchant, "
                + "test or real order, currency or amount) or more than one is complete, so it is kept pending",
                gatewayOrderId);
        }

        return reading.Status;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The check behind the admin's Test Connection button: it asks 2Checkout for the first order of the account with
    /// the saved merchant code and secret key, so a wrong key shows as unavailable. A setting that is missing or not
    /// understood is unavailable too, and a missing buy link secret word makes the plugin degraded, because payments
    /// can be read but never started. The detail never carries a key or a vendor text.
    /// </remarks>
    public async Task<PluginStatusReport> GetStatusAsync(CancellationToken ct)
    {
        ITwoCheckoutApi client;
        try
        {
            _ = ConfiguredMode();
            _ = AcceptedCurrencies();
            client = CreateClient();
        }
        catch (InvalidOperationException ex)
        {
            return new PluginStatusReport(PluginHealth.Unavailable, ex.Message);
        }

        try
        {
            await client.CheckCredentialsAsync(ct);
        }
        catch (TwoCheckoutApiException ex) when (IsRefusedCredentials(ex))
        {
            return new PluginStatusReport(
                PluginHealth.Unavailable, "2Checkout refused the merchant code or the secret key.");
        }
        catch (TwoCheckoutApiException ex)
        {
            return new PluginStatusReport(PluginHealth.Unavailable, $"2Checkout could not be asked: {ex.Message}");
        }

        return string.IsNullOrWhiteSpace(GetConfig(TwoCheckoutConfigKeys.SecretWord))
            ? new PluginStatusReport(
                PluginHealth.Degraded,
                "The secret key works, but the buy link secret word is not saved, so payments cannot be started.")
            : new PluginStatusReport(PluginHealth.Healthy, "2Checkout accepted the merchant code and the secret key.");
    }

    /// <inheritdoc/>
    /// <remarks>
    /// This overload carries no refund id, so every call is a new refund: two refunds of the same amount are both
    /// legitimate, and nothing is recorded in the store because no retry could ever find the record. The host calls
    /// <see cref="RefundAsync(RefundInstruction, CancellationToken)"/> instead.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="gatewayOrderId"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is not above zero.</exception>
    /// <exception cref="InvalidOperationException">
    /// The payment has no single complete order that checks out, or a setting is missing or not understood.
    /// </exception>
    /// <exception cref="TwoCheckoutApiException">
    /// 2Checkout refused the refund or could not be reached, or did not register the refund.
    /// </exception>
    public async Task<string> RefundAsync(string gatewayOrderId, long amountMinor, CancellationToken ct)
    {
        ValidateRefund(gatewayOrderId, amountMinor);

        var terms = RefundTermsFor(gatewayOrderId, amountMinor, ConfiguredCurrency());
        return await _refunds.RefundAsync(CreateClient(), terms, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// <para>
    /// 2Checkout has no idempotency key for a refund and its order does not report what was refunded, so the host's
    /// <see cref="RefundInstruction.RefundId"/> is recorded in the plugin's store by <see cref="TwoCheckoutRefunds"/>:
    /// before the call as started, after it as done with the reference of the refund. A retry finds the record first.
    /// A started record means the attempt may or may not have reached 2Checkout, so nothing is sent again and the
    /// refund is raised for an administrator to check in the 2Checkout account; the <c>refund_release_entries</c>
    /// setting lets the administrator release one attempt.
    /// </para>
    /// <para>
    /// <see cref="RefundInstruction.TransactionId"/> is the reference number of the order the plugin reported when the
    /// payment became paid. When the host holds it, the order is read by that number and checked like any other, so the
    /// refund does not depend on how far back the search of the orders reaches; without it, the search and the kept
    /// order find the order as before.
    /// </para>
    /// <para>
    /// <see cref="RefundInstruction.AlreadyRefundedMinor"/> is not used, because the plugin does not read the refunds
    /// 2Checkout holds for an order (see the README).
    /// </para>
    /// <para>
    /// A plain store has no compare and set, so there two calls for one refund id at the same moment could both find no
    /// record, and the plugin relies on the host's claim lease, which lets one attempt of a refund id run at a time. A
    /// store with the advanced capabilities writes the first record only if none exists, so only one of the two starts.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="instruction"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The refund id or the gateway order id of the instruction is empty.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The amount of the instruction is not above zero.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The currency of the instruction is not one this plugin knows, the refund id was used for another amount, an earlier attempt under it may have reached 2Checkout and is not
    /// released, the record kept for it is unreadable, another call has just started it, the store is full, the payment
    /// has no single complete order that checks out, or a setting is missing or not understood.
    /// </exception>
    /// <exception cref="TwoCheckoutApiException">
    /// 2Checkout refused the refund or could not be reached, or did not register the refund.
    /// </exception>
    public async Task<string> RefundAsync(RefundInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instruction);

        // A blank id would protect nothing and share one record with every refund that carries no id.
        ArgumentException.ThrowIfNullOrWhiteSpace(instruction.RefundId);
        ValidateRefund(instruction.GatewayOrderId, instruction.AmountMinor);

        var terms = RefundTermsFor(
            instruction.GatewayOrderId,
            instruction.AmountMinor,
            RefundCurrency(instruction),
            instruction.TransactionId);
        return await _refunds.RefundAsync(CreateClient(), terms, instruction.RefundId, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The one route is 2Checkout's Instant Payment Notification, declared under <c>api.callbacks</c>. It is verified by
    /// its signature, made with the API secret key, and only asks the host to read the order named by its external
    /// reference; see <see cref="TwoCheckoutIpnEndpoint"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="call"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The <c>secret_key</c> setting is missing.</exception>
    public async Task<PluginReply> HandleAsync(PluginCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);

        // The manifest declares no client or admin route, so such a call is not one the plugin expects.
        return call.Area == PluginArea.Callback
            ? await _ipn.HandleAsync(call, Require(TwoCheckoutConfigKeys.SecretKey), ct)
            : PluginReply.Problem((int)HttpStatusCode.Forbidden, CallbackOnlyCode);
    }

    /// <summary>Tells whether a failure is 2Checkout refusing the merchant code or the secret key.</summary>
    /// <param name="failure">The failure of the credentials probe.</param>
    /// <returns><see langword="true"/> for a refusal with the status 401 or 403.</returns>
    private static bool IsRefusedCredentials(TwoCheckoutApiException failure)
    {
        return failure is
        {
            Kind: TwoCheckoutFailureKind.Refused,
            HttpStatus: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
        };
    }

    /// <summary>Refuses the arguments of a refund that can never be carried out.</summary>
    /// <param name="gatewayOrderId">The external reference of the payment.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <exception cref="ArgumentException"><paramref name="gatewayOrderId"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is not above zero.</exception>
    private static void ValidateRefund(string gatewayOrderId, long amountMinor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gatewayOrderId);
        if (amountMinor <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amountMinor),
                amountMinor,
                "A refund amount must be positive.");
        }
    }

    /// <summary>Reads what a refund is made of from the settings of this moment.</summary>
    /// <param name="gatewayOrderId">The external reference of the payment.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="currency">The currency the refunded payment was charged in.</param>
    /// <param name="refNo">
    /// The reference number of the order the host recorded for the payment, or <see langword="null"/> when it holds
    /// none.
    /// </param>
    /// <returns>The terms of the refund.</returns>
    /// <exception cref="InvalidOperationException">A setting is missing or not understood.</exception>
    private TwoCheckoutRefundTerms RefundTermsFor(
        string gatewayOrderId, long amountMinor, TwoCheckoutCurrency currency, string? refNo = null)
    {
        return new TwoCheckoutRefundTerms(
            Expect(gatewayOrderId, [currency]),
            amountMinor,
            ConfiguredRefundReason(),
            GetConfig(TwoCheckoutConfigKeys.RefundReleaseEntries),
            refNo);
    }

    /// <summary>
    /// Builds what an order must be to count as the payment of a gateway order id, under the settings of this moment.
    /// </summary>
    /// <param name="gatewayOrderId">The external reference of the payment.</param>
    /// <param name="currencies">The currencies the order may have been paid in.</param>
    /// <returns>The expectation.</returns>
    /// <exception cref="InvalidOperationException">A setting is missing or not understood.</exception>
    private TwoCheckoutExpectation Expect(string gatewayOrderId, IReadOnlyList<TwoCheckoutCurrency> currencies)
    {
        return new TwoCheckoutExpectation(
            gatewayOrderId,
            ConfiguredMerchantCode(),
            ConfiguredMode(),
            currencies);
    }

    /// <summary>
    /// Gets the low-level client for the plugin's current settings. It holds no state beyond the credentials, so it is
    /// built per call and a changed setting takes effect at once. This is the only place a client is built.
    /// </summary>
    /// <returns>A configured <see cref="ITwoCheckoutApi"/>.</returns>
    /// <exception cref="InvalidOperationException">
    /// The merchant code or the secret key is missing, or the merchant code is not a plain word.
    /// </exception>
    private ITwoCheckoutApi CreateClient()
    {
        var options = new TwoCheckoutClientOptions(ConfiguredMerchantCode(), Require(TwoCheckoutConfigKeys.SecretKey));
        return new TwoCheckoutApiClient(_http, options, _time, _logger);
    }

    /// <summary>Reads the <c>merchant_code</c> setting.</summary>
    /// <returns>The merchant code, trimmed.</returns>
    /// <exception cref="InvalidOperationException">
    /// The setting is missing, or holds anything but letters, digits, dots, hyphens and underscores.
    /// </exception>
    private string ConfiguredMerchantCode()
    {
        var merchantCode = Require(TwoCheckoutConfigKeys.MerchantCode);
        return TwoCheckoutIdentifiers.IsMerchantCode(merchantCode)
            ? merchantCode
            : throw new InvalidOperationException(
                $"2Checkout: the '{TwoCheckoutConfigKeys.MerchantCode}' setting must be 1 to "
                + $"{TwoCheckoutIdentifiers.MaxMerchantCodeLength} letters, digits, dots, hyphens or underscores.");
    }

    /// <summary>
    /// Reads the <c>mode</c> setting. An empty one is refused like a wrong one, so a half-configured plugin never
    /// guesses between test and real orders.
    /// </summary>
    /// <returns>The mode.</returns>
    /// <exception cref="InvalidOperationException">
    /// The setting is empty or holds something other than <c>test</c> or <c>live</c>.
    /// </exception>
    private TwoCheckoutMode ConfiguredMode()
    {
        return GetConfig(TwoCheckoutConfigKeys.Mode)?.Trim().ToLowerInvariant() switch
        {
            TestModeName => TwoCheckoutMode.Test,
            LiveModeName => TwoCheckoutMode.Live,
            _ => throw new InvalidOperationException(
                $"2Checkout: the '{TwoCheckoutConfigKeys.Mode}' setting must be '{TestModeName}' or '{LiveModeName}'."),
        };
    }

    /// <summary>
    /// Reads the <c>currency</c> setting. An empty one is refused like a wrong one, so a half-configured plugin never
    /// charges in a currency nobody chose.
    /// </summary>
    /// <returns>The currency.</returns>
    /// <exception cref="InvalidOperationException">
    /// The setting is empty or names a currency this plugin does not charge in.
    /// </exception>
    private TwoCheckoutCurrency ConfiguredCurrency()
    {
        var alpha = Require(TwoCheckoutConfigKeys.Currency);
        return TwoCheckoutCurrencies.FromAlpha(alpha)
            ?? throw new InvalidOperationException($"2Checkout: '{alpha}' is not a currency this plugin charges in.");
    }

    /// <summary>
    /// Reads every currency the plugin charges in: the <c>currency</c> setting first, then the
    /// <c>additional_currencies</c> setting. An entry that is not a currency of this plugin is refused like a wrong
    /// value, so a typo never silently narrows what is charged.
    /// </summary>
    /// <returns>The currencies, the default one first, without repeats.</returns>
    /// <exception cref="InvalidOperationException">A currency setting is empty or names an unknown currency.</exception>
    private IReadOnlyList<TwoCheckoutCurrency> AcceptedCurrencies()
    {
        var additional = TwoCheckoutCurrencies.ParseList(
            GetConfig(TwoCheckoutConfigKeys.AdditionalCurrencies), out var unknown);
        if (unknown is not null)
        {
            throw new InvalidOperationException(
                $"2Checkout: '{unknown}' in the '{TwoCheckoutConfigKeys.AdditionalCurrencies}' setting is not a "
                + "currency this plugin charges in.");
        }

        var configured = ConfiguredCurrency();
        return [configured, .. additional.Where(c => c != configured)];
    }

    /// <summary>Picks the currency a payment is charged in: the one the host sent, else the configured one.</summary>
    /// <param name="instruction">The payment instruction.</param>
    /// <returns>The currency of the buy link.</returns>
    /// <exception cref="ArgumentException">The instruction names a currency the plugin does not charge in.</exception>
    /// <exception cref="InvalidOperationException">A currency setting is empty or names an unknown currency.</exception>
    private TwoCheckoutCurrency ChargeCurrency(PaymentInstruction instruction)
    {
        // A null currency is a host older than SDK 3.19.0, which only sends invoices in CurrencyCode.
        if (instruction.Currency is null)
        {
            return ConfiguredCurrency();
        }

        return AcceptedCurrencies().FirstOrDefault(c => c.Numeric == instruction.Currency)
            ?? throw new ArgumentException("The invoice currency is not one this plugin charges in.", nameof(instruction));
    }

    /// <summary>
    /// Picks the currency a refunded payment was charged in. A currency the operator has since removed from the
    /// settings is still honoured, because the order is checked to carry exactly that currency.
    /// </summary>
    /// <param name="instruction">The refund instruction.</param>
    /// <returns>The currency of the refund.</returns>
    /// <exception cref="InvalidOperationException">
    /// The instruction names a currency this plugin does not know, or the currency setting is empty or wrong.
    /// </exception>
    private TwoCheckoutCurrency RefundCurrency(RefundInstruction instruction)
    {
        // A null currency is a host older than SDK 3.19.0, whose amounts are in CurrencyCode.
        return instruction.Currency is null
            ? ConfiguredCurrency()
            : TwoCheckoutCurrencies.FromNumeric(instruction.Currency)
                ?? throw new InvalidOperationException("2Checkout: the refunded payment's currency is not one this plugin knows.");
    }

    /// <summary>Reads the <c>refund_reason</c> setting, defaulting to the platform reason <c>Other</c>.</summary>
    /// <returns>The refund reason, trimmed.</returns>
    private string ConfiguredRefundReason()
    {
        var raw = GetConfig(TwoCheckoutConfigKeys.RefundReason);
        return string.IsNullOrWhiteSpace(raw) ? DefaultRefundReason : raw.Trim();
    }

    /// <summary>Reads a required setting, throwing when it is not configured.</summary>
    /// <param name="key">The setting key.</param>
    /// <returns>The setting's value, trimmed of the spaces a pasted value often carries.</returns>
    /// <exception cref="InvalidOperationException">The setting is missing or empty.</exception>
    private string Require(string key)
    {
        var value = GetConfig(key)?.Trim();
        return string.IsNullOrEmpty(value)
            ? throw new InvalidOperationException($"2Checkout: '{key}' setting is required.")
            : value;
    }
}
