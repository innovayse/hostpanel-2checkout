using Hostpanel.Sdk.Base;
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
/// and refunds a completed order on request. It declares no callback route: payments settle through the host's polling
/// of the status. It does not implement <see cref="IPaymentCancelPlugin"/>: a link nobody pays creates no order and
/// needs no call. Configured from the admin Integrations page through the <c>integration:2checkout:*</c> settings.
/// </summary>
public sealed class TwoCheckoutPaymentGateway : PaymentGatewayBase, IPaymentPlugin
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "2checkout";

    /// <summary>
    /// The currency used until an administrator picks another, so a fresh install charges nothing unexpected.
    /// </summary>
    private const string DefaultCurrency = "USD";

    /// <summary>The refund reason used until an administrator names one of the account.</summary>
    private const string DefaultRefundReason = "Other";

    /// <summary>The <c>mode</c> setting value that selects test orders.</summary>
    private const string TestModeName = "test";

    /// <summary>The <c>mode</c> setting value that selects real orders.</summary>
    private const string LiveModeName = "live";

    /// <summary>Structured logger, also passed through to the API client.</summary>
    private readonly ILogger<TwoCheckoutPaymentGateway> _logger;

    /// <summary>HTTP client used for every call to 2Checkout.</summary>
    private readonly HttpClient _http;

    /// <summary>The refund records, kept in the plugin's own storage.</summary>
    private readonly TwoCheckoutRefundRecords _records;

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
    /// <param name="store">The store that keeps the record of every refund.</param>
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
        _records = new TwoCheckoutRefundRecords(store);
        _time = time;
    }

    /// <inheritdoc/>
    public string CurrencyCode => ConfiguredCurrency().Numeric;

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="instruction"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The return address is not an absolute https address, or the order number cannot become an external reference.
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
            ConfiguredCurrency(),
            instruction.AmountMinor,
            TwoCheckoutProductNames.For(instruction.Description, instruction.OrderNumber),
            reference,
            instruction.ReturnUrl,
            ConfiguredMode());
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

        var expectation = Expect(gatewayOrderId);
        var orders = await CreateClient().FindOrdersAsync(gatewayOrderId, expectation.Mode, ct);
        var reading = TwoCheckoutOrderStatusMapper.Map(orders, expectation);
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

        var expectation = Expect(gatewayOrderId);
        var client = CreateClient();
        var paid = await FindRefundableOrderAsync(client, expectation, ct);
        await client.RefundOrderAsync(paid.RefNo, amountMinor, expectation.Currency, ConfiguredRefundReason(), ct);
        return TwoCheckoutRefundJournal.ReferenceFor(paid.RefNo, TwoCheckoutRefundJournal.NewRefundId());
    }

    /// <inheritdoc/>
    /// <remarks>
    /// <para>
    /// 2Checkout has no idempotency key for a refund and its order does not report what was refunded, so the host's
    /// <see cref="RefundInstruction.RefundId"/> is recorded in the plugin's store: before the call as started, after it
    /// as done with the reference of the refund. Every record carries the number of the attempt, which grows with each
    /// new attempt of the refund id. A retry finds the record first. A done record answers its reference without
    /// calling 2Checkout. A started record means the attempt may or may not have reached 2Checkout, so nothing is sent
    /// again and the refund is raised for an administrator to check in the 2Checkout account. When the order was not
    /// refunded there, the administrator adds the entry the message names (<c>refund-id@attempt</c>) to the
    /// <c>refund_release_entries</c> setting, and the next retry sends the refund as the next attempt. The entry names
    /// one attempt, so it can never release a later one. A refund id that holds a comma, a semicolon or white space
    /// cannot be listed, so an unclear attempt of such a refund cannot be released.
    /// </para>
    /// <para>
    /// <see cref="RefundInstruction.AlreadyRefundedMinor"/> is not used, because 2Checkout does not report a refunded
    /// total to compare it with.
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
    /// The refund id was used for another amount, an earlier attempt under it may have reached 2Checkout and is not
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
        return await RefundCoreAsync(instruction.GatewayOrderId, instruction.AmountMinor, instruction.RefundId, ct);
    }

    /// <summary>
    /// Lets a started record through only when an administrator released its attempt, so the refund may be sent again;
    /// otherwise names the entry that releases it.
    /// </summary>
    /// <param name="earlier">The started record kept under the refund id.</param>
    /// <param name="refundId">The host's stable refund id.</param>
    /// <returns>The entry the administrator listed, which released the attempt of the record.</returns>
    /// <exception cref="InvalidOperationException">
    /// The attempt of the record may have reached 2Checkout and is not released.
    /// </exception>
    private string RequireReleased(TwoCheckoutRefundEntry earlier, string refundId)
    {
        var entry = TwoCheckoutRefundJournal.ReleaseEntryFor(refundId, earlier.Attempt);
        var releasedEntries = GetConfig(TwoCheckoutConfigKeys.RefundReleaseEntries);
        if (!TwoCheckoutRefundJournal.IsReleased(releasedEntries, refundId, earlier.Attempt))
        {
            throw new InvalidOperationException(
                $"2Checkout: attempt {earlier.Attempt} of refund {refundId} may have reached 2Checkout, so it is not "
                + "sent again. Check the order in the 2Checkout account. When it was not refunded there, add "
                + $"'{entry}' to the '{TwoCheckoutConfigKeys.RefundReleaseEntries}' setting; the entry releases this "
                + "attempt only. When it was refunded there, record the refund in the host as a manual refund.");
        }

        return entry;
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

    /// <summary>
    /// Finds the one complete order of a payment that checks out, which is the order a refund goes to.
    /// </summary>
    /// <param name="client">The client of 2Checkout.</param>
    /// <param name="expectation">What the order must be.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The order.</returns>
    /// <exception cref="InvalidOperationException">
    /// The payment has no single complete order that checks out.
    /// </exception>
    /// <exception cref="TwoCheckoutApiException">2Checkout refused the search or could not be reached.</exception>
    private static async Task<TwoCheckoutPaidOrder> FindRefundableOrderAsync(
        ITwoCheckoutApi client,
        TwoCheckoutExpectation expectation,
        CancellationToken ct)
    {
        var orders = await client.FindOrdersAsync(expectation.ExternalReference, expectation.Mode, ct);
        return TwoCheckoutOrderStatusMapper.FindPaidOrder(orders, expectation)
            ?? throw new InvalidOperationException(
                "2Checkout: the payment has no single complete order that checks out, so it cannot be refunded.");
    }

    /// <summary>Refunds a completed order of a paid payment.</summary>
    /// <param name="gatewayOrderId">The external reference of the payment.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <param name="refundId">The stable id of this refund, under which it is recorded.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The reference of the refund; the same one on a repeat under the same refund id.</returns>
    /// <exception cref="ArgumentException"><paramref name="gatewayOrderId"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amountMinor"/> is not above zero.</exception>
    /// <exception cref="InvalidOperationException">
    /// The refund id was used for another amount, an earlier attempt under it may have reached 2Checkout and is not
    /// released, the record kept for it is unreadable, another call has just started it, the store is full, the payment
    /// has no single complete order that checks out, or a setting is missing or not understood.
    /// </exception>
    /// <exception cref="TwoCheckoutApiException">
    /// 2Checkout refused the refund or could not be reached, or did not register the refund.
    /// </exception>
    private async Task<string> RefundCoreAsync(
        string gatewayOrderId,
        long amountMinor,
        string refundId,
        CancellationToken ct)
    {
        ValidateRefund(gatewayOrderId, amountMinor);

        var key = TwoCheckoutRefundJournal.KeyFor(refundId);
        var attempt = TwoCheckoutRefundJournal.FirstAttempt;
        string? releasedEntry = null;
        if (TwoCheckoutRefundJournal.Read(await _records.ReadAsync(key, ct)) is { } earlier)
        {
            // A refused attempt sent nothing, so any amount may follow it; every other record binds the refund id.
            if (earlier.Progress != TwoCheckoutRefundProgress.Refused)
            {
                if (earlier.AmountMinor != amountMinor)
                {
                    throw new InvalidOperationException(
                        "2Checkout: this refund id was already used for another amount.");
                }

                if (earlier is { Progress: TwoCheckoutRefundProgress.Done, Reference: { } done })
                {
                    return done;
                }

                releasedEntry = RequireReleased(earlier, refundId);
            }

            attempt = earlier.Attempt + 1;
        }

        var expectation = Expect(gatewayOrderId);
        var client = CreateClient();
        var paid = await FindRefundableOrderAsync(client, expectation, ct);

        // Written before the call: if the call is made and its answer is lost, a retry must find this record. A later
        // attempt replaces the record of the earlier one in one write, so the store never holds a gap, and the first
        // attempt is written only if no other call has written one for this refund id, so two calls cannot both send.
        var started = TwoCheckoutRefundJournal.Started(amountMinor, attempt);
        if (!await _records.StartAsync(key, started, attempt == TwoCheckoutRefundJournal.FirstAttempt, ct))
        {
            throw new InvalidOperationException(
                "2Checkout: another call has just started this refund id, so this one is not sent. Repeat the refund "
                + "later.");
        }

        if (releasedEntry is not null)
        {
            _logger.LogWarning(
                "2Checkout refund attempt {Entry} was released by an administrator after an unclear attempt, "
                + "so attempt {Attempt} is sent",
                releasedEntry,
                attempt);
        }

        try
        {
            await client.RefundOrderAsync(paid.RefNo, amountMinor, expectation.Currency, ConfiguredRefundReason(), ct);
        }
        catch (TwoCheckoutApiException ex) when (ex.IsDefiniteRefusal)
        {
            // 2Checkout proved it did nothing, so the retry may send the refund again, as the next attempt.
            await RecordRefusalAsync(key, amountMinor, attempt, ex, ct);
            throw;
        }

        var reference = TwoCheckoutRefundJournal.ReferenceFor(paid.RefNo, refundId);
        await _records.DoneAsync(key, TwoCheckoutRefundJournal.Done(amountMinor, attempt, reference), ct);
        return reference;
    }

    /// <summary>
    /// Records that 2Checkout refused an attempt. When the store cannot be written, the refusal that made the write
    /// necessary would be hidden by the store's failure, so it is logged first.
    /// </summary>
    /// <param name="key">The store key of the refund.</param>
    /// <param name="amountMinor">The amount of the refund, in minor units.</param>
    /// <param name="attempt">The number of the attempt that was refused.</param>
    /// <param name="refusal">The refusal that proved nothing was refunded.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the record is written.</returns>
    private async Task RecordRefusalAsync(
        string key,
        long amountMinor,
        int attempt,
        TwoCheckoutApiException refusal,
        CancellationToken ct)
    {
        try
        {
            await _records.RefuseAsync(key, TwoCheckoutRefundJournal.Refused(amountMinor, attempt), ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // A cancelled call is the caller's own decision, not a store fault, so it is passed on without this line.
            _logger.LogError(
                "2Checkout refused the refund ({Failure}), but the refusal could not be recorded, "
                + "so a retry is not sent",
                refusal.Message);
            throw;
        }
    }

    /// <summary>
    /// Builds what an order must be to count as the payment of a gateway order id, under the settings of this moment.
    /// </summary>
    /// <param name="gatewayOrderId">The external reference of the payment.</param>
    /// <returns>The expectation.</returns>
    /// <exception cref="InvalidOperationException">A setting is missing or not understood.</exception>
    private TwoCheckoutExpectation Expect(string gatewayOrderId)
    {
        return new TwoCheckoutExpectation(
            gatewayOrderId,
            ConfiguredMerchantCode(),
            ConfiguredMode(),
            ConfiguredCurrency());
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
    /// Reads the <c>mode</c> setting; an empty one means test, so a half-configured plugin moves no real money.
    /// </summary>
    /// <returns>The mode.</returns>
    /// <exception cref="InvalidOperationException">
    /// The setting holds something other than <c>test</c> or <c>live</c>.
    /// </exception>
    private TwoCheckoutMode ConfiguredMode()
    {
        var raw = GetConfig(TwoCheckoutConfigKeys.Mode)?.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return TwoCheckoutMode.Test;
        }

        return raw.ToLowerInvariant() switch
        {
            TestModeName => TwoCheckoutMode.Test,
            LiveModeName => TwoCheckoutMode.Live,
            _ => throw new InvalidOperationException(
                $"2Checkout: the '{TwoCheckoutConfigKeys.Mode}' setting must be '{TestModeName}' or '{LiveModeName}'."),
        };
    }

    /// <summary>Reads the <c>currency</c> setting, defaulting to US dollars.</summary>
    /// <returns>The currency.</returns>
    /// <exception cref="InvalidOperationException">
    /// The setting names a currency this plugin does not charge in.
    /// </exception>
    private TwoCheckoutCurrency ConfiguredCurrency()
    {
        var raw = GetConfig(TwoCheckoutConfigKeys.Currency);
        var alpha = string.IsNullOrWhiteSpace(raw) ? DefaultCurrency : raw.Trim();
        return TwoCheckoutCurrencies.FromAlpha(alpha)
            ?? throw new InvalidOperationException($"2Checkout: '{alpha}' is not a currency this plugin charges in.");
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
