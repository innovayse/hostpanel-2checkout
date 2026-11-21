using System.Security.Cryptography;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Application;

/// <summary>
/// 2Checkout's Instant Payment Notification as the host delivers it: a callback call with the posted form. A verified
/// notification for an order of the host only asks the host to read that order, and is acknowledged with the signed
/// tag. A notification that does not verify is refused and asks for nothing. The status in the notification is never
/// used, and nothing is recorded or settled.
/// </summary>
public sealed class TwoCheckoutIpnEndpointTests
{
    /// <summary>The acknowledgement time the harness clock gives, written as 2Checkout wants it.</summary>
    private const string AcknowledgedAt = "20261112102030";

    /// <summary>Builds the form of a notification for the sample order, signed with the secret key.</summary>
    /// <param name="reference">The external reference the notification carries.</param>
    /// <param name="key">The key the notification is signed with.</param>
    /// <returns>The form encoded body.</returns>
    private static string SignedBody(string reference, string key = GatewayHarness.SecretKey)
    {
        var fields = new List<(string Name, string Value)>
        {
            ("REFNO", TwoCheckoutSamples.RefNo),
            ("REFNOEXT", reference),
            ("ORDERSTATUS", "COMPLETE"),
            ("IPN_PID[]", "1"),
            ("IPN_PNAME[]", "Invoice INV-1001"),
            ("IPN_DATE", "20261112102000"),
        };
        var message = string.Concat(fields.Select(f => Encoding.UTF8.GetByteCount(f.Value) + f.Value));
        var signature = Convert.ToHexString(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(message))).ToLowerInvariant();
        fields.Add(("SIGNATURE_SHA2_256", signature));
        return string.Join("&", fields.Select(f => Uri.EscapeDataString(f.Name) + "=" + Uri.EscapeDataString(f.Value)));
    }

    /// <summary>Builds the callback call the host would forward.</summary>
    /// <param name="body">The posted form.</param>
    /// <param name="host">The host API the call carries.</param>
    /// <param name="area">The area the call is made through.</param>
    /// <returns>The call.</returns>
    private static PluginCall CallWith(string body, FakePluginHost host, PluginArea area = PluginArea.Callback)
    {
        return new PluginCall
        {
            Area = area,
            Method = PluginRouteMethod.Post,
            Route = "/ipn",
            Language = "en",
            Caller = new PluginCaller { UserRef = "callback" },
            Host = host,
            Store = new FakePluginStore(),
            Body = Encoding.UTF8.GetBytes(body),
            ContentType = "application/x-www-form-urlencoded",
        };
    }

    /// <summary>Reads the text of a raw reply.</summary>
    /// <param name="reply">The reply.</param>
    /// <returns>The body as text.</returns>
    private static string TextOf(PluginReply reply)
    {
        return Encoding.UTF8.GetString(reply.RawBody.Span);
    }

    /// <summary>
    /// A verified notification for an order of the host asks the host to read that order and is acknowledged with the
    /// signed tag, as plain text with status 200.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_VerifiedNotification_AsksTheHostToReadTheOrderAndAcknowledges()
    {
        var harness = new GatewayHarness();
        var host = new RecordingPaymentHost();

        var reply = await harness.Gateway.HandleAsync(
            CallWith(SignedBody(TwoCheckoutSamples.Reference), host), CancellationToken.None);

        Assert.Equal(PluginReplyKind.Raw, reply.Kind);
        Assert.Equal(200, reply.Status);
        Assert.StartsWith("text/plain", reply.ContentType, StringComparison.Ordinal);
        Assert.StartsWith($"<sig algo=\"sha256\" date=\"{AcknowledgedAt}\">", TextOf(reply), StringComparison.Ordinal);
        Assert.Equal(TwoCheckoutSamples.Reference, Assert.Single(host.Requested));
    }

    /// <summary>The notification only asks for a read: no call to 2Checkout is made and nothing is stored.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_VerifiedNotification_MakesNoCallToTwoCheckoutAndStoresNothing()
    {
        var harness = new GatewayHarness();

        await harness.Gateway.HandleAsync(
            CallWith(SignedBody(TwoCheckoutSamples.Reference), new RecordingPaymentHost()), CancellationToken.None);

        Assert.Empty(harness.Handler.Requests);
        Assert.Empty(harness.Store.Values);
    }

    /// <summary>A notification signed with another key is refused with 403 and asks the host for nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_NotificationSignedByAnotherKey_IsRefused()
    {
        var harness = new GatewayHarness();
        var host = new RecordingPaymentHost();

        var reply = await harness.Gateway.HandleAsync(
            CallWith(SignedBody(TwoCheckoutSamples.Reference, "another-key"), host), CancellationToken.None);

        Assert.Equal(PluginReplyKind.Raw, reply.Kind);
        Assert.Equal(403, reply.Status);
        Assert.Equal("<EPAYMENT>Error. Cannot verify signature.</EPAYMENT>", TextOf(reply));
        Assert.Empty(host.Requested);
        Assert.Contains(
            harness.Logger.Entries, e => e.Message.Contains("signature does not verify", StringComparison.Ordinal));
    }

    /// <summary>A notification that carries no signature is refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_NotificationWithoutASignature_IsRefused()
    {
        var host = new RecordingPaymentHost();

        var reply = await new GatewayHarness().Gateway.HandleAsync(
            CallWith("REFNO=999001&REFNOEXT=hostpanel-INV-1001&ORDERSTATUS=COMPLETE", host), CancellationToken.None);

        Assert.Equal(403, reply.Status);
        Assert.Empty(host.Requested);
    }

    /// <summary>
    /// A notification changed after signing is refused, so the status it carries can never be forged into a read.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_NotificationChangedAfterSigning_IsRefused()
    {
        var host = new RecordingPaymentHost();
        var forged = SignedBody(TwoCheckoutSamples.Reference).Replace("COMPLETE", "PENDING", StringComparison.Ordinal);

        var reply = await new GatewayHarness().Gateway.HandleAsync(CallWith(forged, host), CancellationToken.None);

        Assert.Equal(403, reply.Status);
        Assert.Empty(host.Requested);
    }

    /// <summary>
    /// A verified notification for an order that is not one of the host's, or for none, is acknowledged without a
    /// request, so 2Checkout stops sending it.
    /// </summary>
    /// <param name="reference">The external reference the notification carries.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("other-system-order")]
    [InlineData("hostpanel-")]
    [InlineData("hostpanel-has space")]
    [InlineData("")]
    public async Task HandleAsync_VerifiedNotificationForAnotherOrder_IsAcknowledgedWithoutARequest(string reference)
    {
        var host = new RecordingPaymentHost();

        var reply = await new GatewayHarness().Gateway.HandleAsync(
            CallWith(SignedBody(reference), host), CancellationToken.None);

        Assert.Equal(200, reply.Status);
        Assert.Empty(host.Requested);
    }

    /// <summary>
    /// A host that cannot be asked to read an order still gets its notification acknowledged: the plugin works without
    /// the request, because the host also reads pending orders on its own schedule.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_HostWithoutThePaymentApi_IsAcknowledgedWithoutARequest()
    {
        var reply = await new GatewayHarness().Gateway.HandleAsync(
            CallWith(SignedBody(TwoCheckoutSamples.Reference), new FakePluginHost()), CancellationToken.None);

        Assert.Equal(200, reply.Status);
        Assert.StartsWith("<sig ", TextOf(reply), StringComparison.Ordinal);
    }

    /// <summary>A call that is not a callback is not served.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_CallThatIsNotACallback_IsRefused()
    {
        var host = new RecordingPaymentHost();

        var reply = await new GatewayHarness().Gateway.HandleAsync(
            CallWith(SignedBody(TwoCheckoutSamples.Reference), host, PluginArea.Client), CancellationToken.None);

        Assert.Equal(PluginReplyKind.Problem, reply.Kind);
        Assert.Equal(403, reply.Status);
        Assert.Empty(host.Requested);
    }

    /// <summary>
    /// Without the API secret key nothing can be verified, so the call fails as a misconfigured plugin and no request
    /// is made.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_WithoutTheSecretKey_FailsAndAsksForNothing()
    {
        var harness = new GatewayHarness(new Dictionary<string, string?> { [TwoCheckoutConfigKeys.SecretKey] = null });
        var host = new RecordingPaymentHost();

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Gateway.HandleAsync(
            CallWith(SignedBody(TwoCheckoutSamples.Reference), host), CancellationToken.None));

        Assert.Empty(host.Requested);
    }

    /// <summary>Neither the key nor the notification's fields reach a log line.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task HandleAsync_RefusedNotification_LogsNoSecretAndNoField()
    {
        var harness = new GatewayHarness();

        await harness.Gateway.HandleAsync(
            CallWith(SignedBody(TwoCheckoutSamples.Reference, "another-key"), new RecordingPaymentHost()),
            CancellationToken.None);

        Assert.All(
            harness.Logger.Entries,
            e =>
            {
                Assert.DoesNotContain(GatewayHarness.SecretKey, e.Message, StringComparison.Ordinal);
                Assert.DoesNotContain(TwoCheckoutSamples.RefNo, e.Message, StringComparison.Ordinal);
                Assert.DoesNotContain(TwoCheckoutSamples.Reference, e.Message, StringComparison.Ordinal);
            });
    }
}
