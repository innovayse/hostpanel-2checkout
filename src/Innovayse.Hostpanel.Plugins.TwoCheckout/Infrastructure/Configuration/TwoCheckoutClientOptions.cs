namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Infrastructure.Configuration;

/// <summary>
/// The merchant code and the secret key a <see cref="TwoCheckoutApiClient"/> authenticates its calls with.
/// </summary>
internal sealed class TwoCheckoutClientOptions
{
    /// <summary>Initializes the options.</summary>
    /// <param name="merchantCode">The merchant code of the account.</param>
    /// <param name="secretKey">The API secret key of the account.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="merchantCode"/> or <paramref name="secretKey"/> is empty.
    /// </exception>
    public TwoCheckoutClientOptions(string merchantCode, string secretKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(merchantCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(secretKey);

        MerchantCode = merchantCode;
        SecretKey = secretKey;
    }

    /// <summary>Gets the merchant code, which the authentication header names.</summary>
    public string MerchantCode { get; }

    /// <summary>Gets the API secret key; never written to a log or an exception message.</summary>
    public string SecretKey { get; }

    /// <summary>Describes the options without the key, so a log line or a failed assertion cannot leak it.</summary>
    /// <returns>The description.</returns>
    public override string ToString()
    {
        return $"TwoCheckoutClientOptions {{ MerchantCode = {MerchantCode}, SecretKey = *** }}";
    }
}
