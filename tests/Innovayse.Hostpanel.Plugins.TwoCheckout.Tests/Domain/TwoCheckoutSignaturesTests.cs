using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>
/// The two keyed hashes, checked against the worked examples of the 2Checkout documentation and against values
/// computed by hand.
/// </summary>
public sealed class TwoCheckoutSignaturesTests
{
    /// <summary>The secret word of the documentation's buy link example.</summary>
    private const string DocumentationSecretWord = "secret_wordbuylink";

    /// <summary>The signature the documentation gives for its buy link example.</summary>
    private const string DocumentationSignature = "c2225743f22e3b698b2f31052e35ec7602b787c804eaac1e0cd127a9a06b5762";

    /// <summary>
    /// The parameters of the documentation's buy link example that require a signature, in no particular order.
    /// </summary>
    private static readonly KeyValuePair<string, string>[] DocumentationParameters =
    [
        new("type", "digital"),
        new("price", "10"),
        new("qty", "1"),
        new("prod", "Software"),
        new("expiration", "1893456000"),
        new("currency", "USD"),
    ];

    /// <summary>The buy link signature of the documentation's worked example comes out exactly as published.</summary>
    [Fact]
    public void ForBuyLink_DocumentationExample_MatchesThePublishedSignature()
    {
        var signature = TwoCheckoutSignatures.ForBuyLink(DocumentationParameters, DocumentationSecretWord);

        Assert.Equal(DocumentationSignature, signature);
    }

    /// <summary>The order the parameters are given in does not matter: they are sorted by name first.</summary>
    [Fact]
    public void ForBuyLink_ParametersInAnyOrder_GiveTheSameSignature()
    {
        var reversed = DocumentationParameters.Reverse().ToArray();

        Assert.Equal(
            TwoCheckoutSignatures.ForBuyLink(DocumentationParameters, DocumentationSecretWord),
            TwoCheckoutSignatures.ForBuyLink(reversed, DocumentationSecretWord));
    }

    /// <summary>
    /// A value with special characters is serialized with its length in bytes, not in characters, as
    /// the documentation says.
    /// </summary>
    [Fact]
    public void ForBuyLink_NonAsciiValue_CountsBytes()
    {
        var greek = new KeyValuePair<string, string>("prod", "ελληνικά");

        var signature = TwoCheckoutSignatures.ForBuyLink([greek], "k");

        // The documentation's own example: eight Greek letters are sixteen bytes, so the value is 16ελληνικά.
        Assert.Equal("c5bbf8397ab55bab81e9f47c56100a69286aa0d2e31f87c4434c3270a072f7d7", signature);
    }

    /// <summary>Another secret word gives another signature, so the signature depends on the secret.</summary>
    [Fact]
    public void ForBuyLink_OtherSecretWord_GivesAnotherSignature()
    {
        Assert.NotEqual(
            DocumentationSignature,
            TwoCheckoutSignatures.ForBuyLink(DocumentationParameters, "another-word"));
    }

    /// <summary>An empty secret word is refused instead of signing with nothing.</summary>
    [Fact]
    public void ForBuyLink_EmptySecretWord_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => TwoCheckoutSignatures.ForBuyLink(DocumentationParameters, string.Empty));
    }

    /// <summary>
    /// The authentication hash of the documentation's example string (merchant code YOURCODE123, 2020-06-18 08:05:46)
    /// comes out as computed by hand.
    /// </summary>
    [Fact]
    public void ForApi_DocumentationExample_MatchesTheHandComputedHash()
    {
        var hash = TwoCheckoutSignatures.ForApi("YOURCODE123", "2020-06-18 08:05:46", "SECRET_KEY");

        Assert.Equal("483fc633a309cadc65b89519f55cc55e0d0611a6e1dfa62ac4d48fc3703a6a42", hash);
    }

    /// <summary>An empty merchant code, date or key is refused.</summary>
    /// <param name="merchantCode">The merchant code.</param>
    /// <param name="date">The request time.</param>
    /// <param name="secretKey">The secret key.</param>
    [Theory]
    [InlineData("", "2020-06-18 08:05:46", "key")]
    [InlineData("CODE", "", "key")]
    [InlineData("CODE", "2020-06-18 08:05:46", "")]
    public void ForApi_EmptyPart_Throws(string merchantCode, string date, string secretKey)
    {
        Assert.Throws<ArgumentException>(() => TwoCheckoutSignatures.ForApi(merchantCode, date, secretKey));
    }
}
