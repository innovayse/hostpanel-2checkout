using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Manifest;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Configuration;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests;

/// <summary>The shipped <c>plugin.json</c>: it must read as the SDK's manifest and agree with the code.</summary>
public sealed class PluginManifestTests
{
    /// <summary>
    /// The SHA-256 of the official logo shapes, each as <c>fill|path data</c>, joined by a line feed, in file order.
    /// </summary>
    private const string OfficialLogoShapesDigest = "4ce0e129e1096709411a659625f44636a788df01372208d0e734f108750c2fb1";

    /// <summary>The languages the manifest carries texts in.</summary>
    private static readonly string[] Languages = ["en", "hy", "ru"];

    /// <summary>
    /// Reads the manifest the way the SDK types describe it: camelCase names, enum names in any case.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Loads the manifest as written in the repository.</summary>
    /// <returns>The manifest.</returns>
    private static PluginManifest Load()
    {
        return JsonSerializer.Deserialize<PluginManifest>(PluginFiles.ReadManifestText(), Options)
            ?? throw new InvalidOperationException("plugin.json is empty.");
    }

    /// <summary>
    /// The manifest declares version 2, a payment plugin, and the id the code reads its settings under.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresAV2PaymentPlugin()
    {
        var manifest = Load();

        Assert.Equal(2, manifest.ManifestVersion);
        Assert.Equal(PluginType.Payment, manifest.Type);
        Assert.Equal(TwoCheckoutPaymentGateway.PluginId, manifest.Id);
        Assert.Matches("^[a-z0-9-]{1,64}$", manifest.Id);
        Assert.Equal("1.0", manifest.SdkVersion);
        Assert.True(manifest.ShowInIntegrations);
    }

    /// <summary>
    /// The plugin declares the endpoints capability and one public callback route, the notification address of
    /// 2Checkout. The route has no permission and is not streaming, there is no client or admin route and no external
    /// origin, and the gateway implements the contract the capability names.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresTheEndpointsCapabilityAndTheNotificationRoute()
    {
        var manifest = Load();

        Assert.Equal(new[] { PluginCapabilities.Endpoints }, manifest.Capabilities);
        var route = Assert.Single(manifest.Api.Callbacks);
        Assert.Equal(PluginRouteMethod.Post, route.Method);
        Assert.Equal("/ipn", route.Path);
        Assert.Empty(manifest.Api.CallbackProblems());
        Assert.Empty(manifest.Api.Client);
        Assert.Empty(manifest.Api.Admin);
        Assert.Empty(manifest.ExternalOrigins);
        Assert.True(typeof(IPluginEndpoints).IsAssignableFrom(typeof(TwoCheckoutPaymentGateway)));
    }

    /// <summary>
    /// The gateway does not claim the cancel capability: a link nobody pays creates no order and needs no call.
    /// </summary>
    [Fact]
    public void Gateway_IsNotAPaymentCancelPlugin()
    {
        Assert.False(typeof(IPaymentCancelPlugin).IsAssignableFrom(typeof(TwoCheckoutPaymentGateway)));
    }

    /// <summary>The plugin compiles against the SDK major the host requires.</summary>
    [Fact]
    public void Plugin_IsBuiltAgainstSdkThree()
    {
        var references = typeof(TwoCheckoutPaymentGateway).Assembly.GetReferencedAssemblies();
        var sdk = references.Single(name => name.Name == "Hostpanel.Sdk");

        Assert.Equal(3, sdk.Version?.Major);
    }

    /// <summary>The entry point names the gateway class, and that class implements the payment contract.</summary>
    [Fact]
    public void Manifest_EntryPointIsThePaymentGateway()
    {
        var manifest = Load();

        var type = typeof(TwoCheckoutPaymentGateway).Assembly.GetType(manifest.EntryPoint);

        Assert.Equal(typeof(TwoCheckoutPaymentGateway), type);
        Assert.True(typeof(IPaymentPlugin).IsAssignableFrom(type));
    }

    /// <summary>The manifest version equals the assembly version, so a release cannot ship a stale manifest.</summary>
    [Fact]
    public void Manifest_VersionMatchesTheAssembly()
    {
        var assemblyVersion = typeof(TwoCheckoutPaymentGateway).Assembly.GetName().Version
            ?? throw new InvalidOperationException("The assembly has no version.");

        var expected = new Version(assemblyVersion.Major, assemblyVersion.Minor, assemblyVersion.Build);

        Assert.Equal(Version.Parse(Load().Version), expected);
    }

    /// <summary>
    /// The settings are typed: the two secrets are secrets, the merchant code and the refund reason are text, the
    /// released refund ids are a text area, the mode and the currency are selects, and the required ones are marked.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresTypedSettings()
    {
        var settings = Load().GetSettings().ToDictionary(s => s.Key);

        Assert.Equal(PluginSettingType.Secret, settings[TwoCheckoutConfigKeys.SecretWord].Type);
        Assert.True(settings[TwoCheckoutConfigKeys.SecretWord].Required);
        Assert.Equal(PluginSettingType.Secret, settings[TwoCheckoutConfigKeys.SecretKey].Type);
        Assert.True(settings[TwoCheckoutConfigKeys.SecretKey].Required);
        Assert.Equal(PluginSettingType.Text, settings[TwoCheckoutConfigKeys.MerchantCode].Type);
        Assert.True(settings[TwoCheckoutConfigKeys.MerchantCode].Required);
        Assert.Equal(PluginSettingType.Text, settings[TwoCheckoutConfigKeys.RefundReason].Type);
        Assert.False(settings[TwoCheckoutConfigKeys.RefundReason].Required);
        Assert.Equal(PluginSettingType.Textarea, settings[TwoCheckoutConfigKeys.RefundReleaseEntries].Type);
        Assert.False(settings[TwoCheckoutConfigKeys.RefundReleaseEntries].Required);

        var mode = settings[TwoCheckoutConfigKeys.Mode];
        Assert.Equal(PluginSettingType.Select, mode.Type);
        Assert.True(mode.Required);
        Assert.Equal(new[] { "test", "live" }, mode.Options.Select(o => o.Value).ToArray());
        Assert.Equal("test", mode.Default);

        Assert.Equal(PluginSettingType.Select, settings[TwoCheckoutConfigKeys.Currency].Type);
    }

    /// <summary>Every setting key the code reads is declared, and nothing is declared that the code ignores.</summary>
    [Fact]
    public void Manifest_DeclaresExactlyTheKeysTheCodeReads()
    {
        var declared = Load().GetSettings().Select(s => s.Key).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        var read = new[]
        {
            TwoCheckoutConfigKeys.Mode,
            TwoCheckoutConfigKeys.MerchantCode,
            TwoCheckoutConfigKeys.SecretWord,
            TwoCheckoutConfigKeys.SecretKey,
            TwoCheckoutConfigKeys.Currency,
            TwoCheckoutConfigKeys.RefundReason,
            TwoCheckoutConfigKeys.RefundReleaseEntries,
        }.OrderBy(k => k, StringComparer.Ordinal).ToArray();

        Assert.Equal(read, declared);
    }

    /// <summary>The currency select offers exactly the currencies the code charges in, each once.</summary>
    [Fact]
    public void Manifest_CurrencySelect_OffersExactlyTheCurrenciesTheCodeChargesIn()
    {
        var currency = Load().GetSettings().Single(s => s.Key == TwoCheckoutConfigKeys.Currency);

        var offered = currency.Options.Select(o => o.Value).OrderBy(v => v, StringComparer.Ordinal).ToList();
        var known = TwoCheckoutCurrencies.All.Select(c => c.Alpha).OrderBy(code => code, StringComparer.Ordinal);

        Assert.NotEmpty(offered);
        Assert.Equal(known, offered);
    }

    /// <summary>The select defaults are real options.</summary>
    [Fact]
    public void Manifest_SelectDefaultsAreOptions()
    {
        foreach (var setting in Load().GetSettings().Where(s => s.Type == PluginSettingType.Select))
        {
            Assert.Contains(setting.Default, setting.Options.Select(o => o.Value));
        }
    }

    /// <summary>
    /// The labels of the mode options are text keys with a sentence in every language, so the admin sees them in their
    /// own language.
    /// </summary>
    [Fact]
    public void Manifest_ModeOptionLabels_AreLocalisedInEveryLanguage()
    {
        var manifest = Load();
        var mode = manifest.GetSettings().Single(s => s.Key == TwoCheckoutConfigKeys.Mode);

        Assert.All(
            mode.Options,
            option => Assert.StartsWith("setting.mode.option.", option.Label, StringComparison.Ordinal));
        foreach (var language in Languages)
        {
            var texts = manifest.Locales[language];
            foreach (var option in mode.Options)
            {
                Assert.True(texts.ContainsKey(option.Label), $"{language} has no text for {option.Label}.");
                Assert.False(string.IsNullOrWhiteSpace(texts[option.Label]));
                Assert.NotEqual(option.Label, texts[option.Label]);
            }
        }
    }

    /// <summary>English, Russian and Armenian define the same keys, none of them empty.</summary>
    [Fact]
    public void Manifest_DefinesTheSameTextKeysInEveryLanguage()
    {
        var locales = Load().Locales;

        Assert.Equal(Languages, locales.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        var english = locales["en"].Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        foreach (var (name, texts) in locales)
        {
            Assert.Equal(english, texts.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
            Assert.All(
                texts.Values,
                text => Assert.False(string.IsNullOrWhiteSpace(text), $"A text of locale {name} is empty."));
        }
    }

    /// <summary>Every label and description of a setting is a text key that exists in the English locale.</summary>
    [Fact]
    public void Manifest_SettingTextsAreKeysOfTheEnglishLocale()
    {
        var manifest = Load();

        foreach (var setting in manifest.GetSettings())
        {
            Assert.Contains(setting.Label, manifest.Locales["en"].Keys);
            Assert.NotNull(setting.Description);
            Assert.Contains(setting.Description, manifest.Locales["en"].Keys);
        }
    }

    /// <summary>
    /// The icon is 2Checkout's official logo: the fill and the path data of every shape hash to the value taken from
    /// the stacked logo file the 2Checkout documentation site publishes (the source named in the readme), so an edit or
    /// a redraw fails here.
    /// </summary>
    [Fact]
    public void Manifest_IconUsesTheOfficialLogoShapes()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "assets", "icon.svg");
        var shapes = XDocument.Load(path).Descendants()
            .Where(e => e.Name.LocalName == "path")
            .Select(e => (string?)e.Attribute("fill") + "|" + (string?)e.Attribute("d"))
            .ToList();

        var bytes = Encoding.UTF8.GetBytes(string.Join("\n", shapes));
        var digest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        Assert.Equal(OfficialLogoShapesDigest, digest);
    }

    /// <summary>
    /// The manifest names an icon inside the package, a hex colour for the fallback block, and the icon file ships and
    /// is a plain SVG: an <c>svg</c> root, no script, no event handler and no reference outside the document.
    /// </summary>
    [Fact]
    public void Manifest_IconIsAPlainSvgInsideThePackage()
    {
        using var manifest = PluginFiles.ReadManifest();
        var icon = manifest.RootElement.GetProperty("icon").GetString() ?? string.Empty;

        Assert.Equal("assets/icon.svg", icon);
        Assert.Matches("^#[0-9a-fA-F]{6}$", manifest.RootElement.GetProperty("color").GetString() ?? string.Empty);

        var path = Path.Combine(AppContext.BaseDirectory, icon);
        Assert.True(File.Exists(path), "The icon named by plugin.json must ship beside the manifest.");

        // XDocument.Load refuses a DTD by default, so an entity cannot pull in anything external.
        var root = XDocument.Load(path).Root ?? throw new InvalidOperationException("The icon has no root.");
        Assert.Equal("svg", root.Name.LocalName);
        Assert.Equal("http://www.w3.org/2000/svg", root.Name.NamespaceName);

        var forbidden = new[]
        {
            "script", "foreignObject", "iframe", "object", "embed", "image", "a", "animate", "set",
        };
        foreach (var element in root.DescendantsAndSelf())
        {
            Assert.DoesNotContain(element.Name.LocalName, forbidden);

            foreach (var attribute in element.Attributes())
            {
                var name = attribute.Name.LocalName;
                Assert.False(
                    name.StartsWith("on", StringComparison.OrdinalIgnoreCase),
                    $"Event handler {name} is not allowed.");

                if (name.Equals("href", StringComparison.OrdinalIgnoreCase))
                {
                    Assert.StartsWith("#", attribute.Value);
                }

                var isNamespaceDeclaration = name == "xmlns"
                    || attribute.Name.NamespaceName == "http://www.w3.org/2000/xmlns/";
                if (!isNamespaceDeclaration)
                {
                    Assert.DoesNotContain("javascript:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("http:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("https:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("data:", attribute.Value, StringComparison.OrdinalIgnoreCase);
                }
            }
        }
    }
}
