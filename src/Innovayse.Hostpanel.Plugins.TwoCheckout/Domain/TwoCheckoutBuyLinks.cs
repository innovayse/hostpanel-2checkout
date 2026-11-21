namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

/// <summary>
/// Builds the hosted ConvertPlus buy link the payer pays on. The link is one dynamic product with one unit. Every
/// parameter 2Checkout requires a signature for is signed with the buy link secret word, so the payer cannot change the
/// amount, the currency or the reference; the secret word itself is never in the link.
/// </summary>
internal static class TwoCheckoutBuyLinks
{
    /// <summary>The address of the hosted checkout every buy link opens.</summary>
    public const string CheckoutAddress = "https://secure.2checkout.com/checkout/buy/";

    /// <summary>The parameter that names the merchant account; not signed.</summary>
    private const string MerchantParameter = "merchant";

    /// <summary>
    /// The parameter that says the product is described in the link instead of the catalog; not signed.
    /// </summary>
    private const string DynamicParameter = "dynamic";

    /// <summary>The parameter that says the product needs no physical delivery; not signed.</summary>
    private const string TangibleParameter = "tangible";

    /// <summary>The parameter that asks for a test order; not signed.</summary>
    private const string TestParameter = "test";

    /// <summary>The parameter that pre-fills the payer's e-mail address; not signed.</summary>
    private const string EmailParameter = "email";

    /// <summary>The parameter that sets the language of the checkout; not signed.</summary>
    private const string LanguageParameter = "language";

    /// <summary>The parameter that pre-fills the payer's full name; not signed.</summary>
    private const string NameParameter = "name";

    /// <summary>The parameter that pre-fills the payer's phone number; not signed.</summary>
    private const string PhoneParameter = "phone";

    /// <summary>The parameter that pre-fills the billing country as a two letter code; not signed.</summary>
    private const string CountryParameter = "country";

    /// <summary>The parameter that carries the signature.</summary>
    private const string SignatureParameter = "signature";

    /// <summary>The currency of the charge; signed.</summary>
    private const string CurrencyParameter = "currency";

    /// <summary>The price of the product; signed.</summary>
    private const string PriceParameter = "price";

    /// <summary>The name of the product; signed.</summary>
    private const string ProductParameter = "prod";

    /// <summary>The quantity of the product; signed.</summary>
    private const string QuantityParameter = "qty";

    /// <summary>The type of the product; signed.</summary>
    private const string TypeParameter = "type";

    /// <summary>The external reference of the order; signed.</summary>
    private const string ExternalReferenceParameter = "order-ext-ref";

    /// <summary>The address the payer returns to; signed.</summary>
    private const string ReturnUrlParameter = "return-url";

    /// <summary>The way the payer returns; signed.</summary>
    private const string ReturnTypeParameter = "return-type";

    /// <summary>The value of the dynamic and test flags and of the quantity.</summary>
    private const string One = "1";

    /// <summary>The value of the tangible flag for a product that is not delivered physically.</summary>
    private const string Zero = "0";

    /// <summary>The type of an ordinary product.</summary>
    private const string ProductType = "PRODUCT";

    /// <summary>The return type that redirects the payer to the return address at once.</summary>
    private const string RedirectReturnType = "redirect";

    /// <summary>Builds and signs a buy link.</summary>
    /// <param name="link">What the link asks 2Checkout to charge.</param>
    /// <param name="secretWord">The buy link secret word.</param>
    /// <returns>The https address of the signed link.</returns>
    public static string Create(TwoCheckoutBuyLink link, string secretWord)
    {
        ArgumentNullException.ThrowIfNull(link);

        var signed = new List<KeyValuePair<string, string>>
        {
            new(CurrencyParameter, link.Currency.Alpha),
            new(PriceParameter, TwoCheckoutAmounts.ToText(link.AmountMinor, link.Currency)),
            new(ProductParameter, link.ProductName),
            new(QuantityParameter, One),
            new(TypeParameter, ProductType),
            new(ExternalReferenceParameter, link.ExternalReference),
            new(ReturnUrlParameter, link.ReturnUrl),
            new(ReturnTypeParameter, RedirectReturnType),
        };

        var all = new List<KeyValuePair<string, string>>
        {
            new(MerchantParameter, link.MerchantCode),
            new(DynamicParameter, One),
            new(TangibleParameter, Zero),
        };
        if (TwoCheckoutModes.IsTest(link.Mode))
        {
            all.Add(new KeyValuePair<string, string>(TestParameter, One));
        }

        // The payer's details are conveniences for the payer, not part of what is charged, so 2Checkout does not ask
        // for them in the signature and a payer who edits them changes nothing that matters.
        var prefilled = new (string Parameter, string? Value)[]
        {
            (EmailParameter, TwoCheckoutPrefill.Email(link.PayerEmail)),
            (LanguageParameter, TwoCheckoutPrefill.Language(link.Language)),
            (NameParameter, TwoCheckoutPrefill.Name(link.PayerName)),
            (PhoneParameter, TwoCheckoutPrefill.Phone(link.PayerPhone)),
            (CountryParameter, TwoCheckoutPrefill.Country(link.BillingCountry)),
        };
        foreach (var (parameter, value) in prefilled)
        {
            if (value is not null)
            {
                all.Add(new KeyValuePair<string, string>(parameter, value));
            }
        }

        all.AddRange(signed);
        var signature = TwoCheckoutSignatures.ForBuyLink(signed, secretWord);
        all.Add(new KeyValuePair<string, string>(SignatureParameter, signature));

        var pairs = all.Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value));
        return CheckoutAddress + "?" + string.Join("&", pairs);
    }
}
