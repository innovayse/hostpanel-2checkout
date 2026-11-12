using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Configuration;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>
/// A gateway wired to the fake 2Checkout, a fake store and a fixed clock, with test mode settings, ready for one test.
/// </summary>
internal sealed class GatewayHarness
{
    /// <summary>The merchant code every harness is configured with.</summary>
    public const string MerchantCode = "TESTMERCH";

    /// <summary>The buy link secret word every harness is configured with; tests assert it never leaks.</summary>
    public const string SecretWord = "secret-word-test-VALUE";

    /// <summary>The API secret key every harness is configured with; tests assert it never leaks.</summary>
    public const string SecretKey = "secret-key-test-VALUE";

    /// <summary>The instant every harness clock tells.</summary>
    public static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 20, 30, TimeSpan.Zero);

    /// <summary>Initializes the harness.</summary>
    /// <param name="overrides">Settings to replace; a <see langword="null"/> value removes the setting.</param>
    /// <param name="plainStore">Whether the gateway gets a store without the advanced capabilities.</param>
    public GatewayHarness(IReadOnlyDictionary<string, string?>? overrides = null, bool plainStore = false)
    {
        var settings = new Dictionary<string, string?>
        {
            [Key(TwoCheckoutConfigKeys.Mode)] = "test",
            [Key(TwoCheckoutConfigKeys.MerchantCode)] = MerchantCode,
            [Key(TwoCheckoutConfigKeys.SecretWord)] = SecretWord,
            [Key(TwoCheckoutConfigKeys.SecretKey)] = SecretKey,
            [Key(TwoCheckoutConfigKeys.Currency)] = "USD",
        };
        foreach (var (name, value) in overrides ?? new Dictionary<string, string?>())
        {
            settings[Key(name)] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var clock = new FixedTimeProvider(Now);
        IPluginStore hostStore = plainStore ? new PlainPluginStore(Store) : Store;
        Gateway = new TwoCheckoutPaymentGateway(configuration, Logger, new HttpClient(Handler), hostStore, clock);
    }

    /// <summary>Gets the fake 2Checkout the gateway talks to.</summary>
    public FakeHttpMessageHandler Handler { get; } = new();

    /// <summary>Gets the store the gateway keeps its refund records in.</summary>
    public FakePluginStore Store { get; } = new();

    /// <summary>Gets the logger the gateway writes to, which keeps every entry for assertions.</summary>
    public CapturingLogger<TwoCheckoutPaymentGateway> Logger { get; } = new();

    /// <summary>Gets the gateway under test.</summary>
    public TwoCheckoutPaymentGateway Gateway { get; }

    /// <summary>Builds the full configuration key of a setting, the way the SDK base class reads it.</summary>
    /// <param name="name">The setting key.</param>
    /// <returns>The key.</returns>
    private static string Key(string name)
    {
        return $"integration:{TwoCheckoutPaymentGateway.PluginId}:{name}";
    }
}
