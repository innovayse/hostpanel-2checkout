using System.Net;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Host;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Application;

/// <summary>
/// Answers 2Checkout's Instant Payment Notification. The notification is only a hint that an order probably changed:
/// the plugin verifies its signature, and for an order of the host asks the host to read it now through
/// <see cref="IPluginHostPaymentApi.RequestOrderReadAsync"/>. It never takes the order status from the notification and
/// marks nothing paid, because the host then calls the status read, which asks 2Checkout for the order itself.
/// </summary>
internal sealed class TwoCheckoutIpnEndpoint
{
    /// <summary>The media type of every answer.</summary>
    private const string TextContentType = "text/plain; charset=utf-8";

    /// <summary>The answer 2Checkout documents for a notification whose signature does not verify.</summary>
    private const string UnverifiedBody = "<EPAYMENT>Error. Cannot verify signature.</EPAYMENT>";

    /// <summary>Gives the time the acknowledgement is signed with.</summary>
    private readonly TimeProvider _time;

    /// <summary>Structured logger; the fields of a notification are never logged.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="TwoCheckoutIpnEndpoint"/> class.</summary>
    /// <param name="time">Gives the time the acknowledgement is signed with.</param>
    /// <param name="logger">Structured logger.</param>
    public TwoCheckoutIpnEndpoint(TimeProvider time, ILogger logger)
    {
        _time = time;
        _logger = logger;
    }

    /// <summary>
    /// Handles one notification. A notification whose signature does not verify is refused with 403 and nothing else
    /// happens. A verified one for an order of the host asks the host to read that order, when the host can be asked,
    /// and is acknowledged with the signed tag 2Checkout waits for; a verified one for any other order is acknowledged
    /// without a request, so 2Checkout stops sending it.
    /// </summary>
    /// <param name="call">The callback call; the posted form is its body.</param>
    /// <param name="secretKey">The secret key of the API, which signs the notification.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A raw plain text reply.</returns>
    public async Task<PluginReply> HandleAsync(PluginCall call, string secretKey, CancellationToken ct)
    {
        var form = TwoCheckoutIpnForm.Parse(call.Body.Span);
        if (!TwoCheckoutIpnSignatures.IsValid(form, secretKey))
        {
            // Nothing of the notification is logged: its fields are the payer's order data.
            _logger.LogWarning("A 2Checkout notification was refused because its signature does not verify");
            return Text(HttpStatusCode.Forbidden, UnverifiedBody);
        }

        var reference = form.First(TwoCheckoutIpnFields.ExternalReference);
        if (TwoCheckoutIdentifiers.IsExternalReference(reference) && call.Host is IPluginHostPaymentApi host)
        {
            await host.RequestOrderReadAsync(reference, ct);
        }

        return Text(HttpStatusCode.OK, TwoCheckoutIpnSignatures.Acknowledgement(form, secretKey, _time.GetUtcNow()));
    }

    /// <summary>Builds a plain text reply.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="body">The text.</param>
    /// <returns>The raw reply.</returns>
    private static PluginReply Text(HttpStatusCode status, string body)
    {
        return PluginReply.Raw((int)status, Encoding.UTF8.GetBytes(body), TextContentType);
    }
}
