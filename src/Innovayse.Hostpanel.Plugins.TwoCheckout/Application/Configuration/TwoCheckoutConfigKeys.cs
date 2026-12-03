namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Application.Configuration;

/// <summary>The setting keys of this plugin, exactly as <c>plugin.json</c> declares them.</summary>
internal static class TwoCheckoutConfigKeys
{
    /// <summary>The mode, <c>test</c> or <c>live</c>.</summary>
    public const string Mode = "mode";

    /// <summary>The merchant code of the 2Checkout account; not a secret, it is part of every buy link.</summary>
    public const string MerchantCode = "merchant_code";

    /// <summary>The buy link secret word that signs the buy links; stored encrypted by the host.</summary>
    public const string SecretWord = "secret_word";

    /// <summary>The API secret key that authenticates the REST API calls; stored encrypted by the host.</summary>
    public const string SecretKey = "secret_key";

    /// <summary>The alphabetic ISO 4217 currency the plugin charges in.</summary>
    public const string Currency = "currency";

    /// <summary>
    /// The further alphabetic ISO 4217 currencies, comma separated, the plugin charges in next to
    /// <see cref="Currency"/>; empty means none.
    /// </summary>
    public const string AdditionalCurrencies = "additional_currencies";

    /// <summary>
    /// The refund reason sent with every refund; one of the reasons defined in the 2Checkout account.
    /// </summary>
    public const string RefundReason = "refund_reason";

    /// <summary>
    /// The <c>refund-id@attempt</c> entries of the refund attempts an administrator checked in the 2Checkout account
    /// and found not refunded there, so the plugin may send them again after an earlier attempt left its record
    /// unclear.
    /// </summary>
    public const string RefundReleaseEntries = "refund_release_entries";
}
