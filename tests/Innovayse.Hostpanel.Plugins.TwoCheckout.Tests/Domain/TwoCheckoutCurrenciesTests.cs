using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Domain;

/// <summary>The currencies the plugin charges in.</summary>
public sealed class TwoCheckoutCurrenciesTests
{
    /// <summary>A currency is found by its code in any case, and carries the numeric code the host uses.</summary>
    /// <param name="alpha">The code as given.</param>
    /// <param name="numeric">The expected numeric code.</param>
    [Theory]
    [InlineData("USD", "840")]
    [InlineData("usd", "840")]
    [InlineData("Eur", "978")]
    [InlineData("JPY", "392")]
    public void FromAlpha_KnownCode_FindsTheCurrency(string alpha, string numeric)
    {
        Assert.Equal(numeric, TwoCheckoutCurrencies.FromAlpha(alpha)?.Numeric);
    }

    /// <summary>A code the plugin does not charge in, an empty one and a missing one find nothing.</summary>
    /// <param name="alpha">The code as given.</param>
    [Theory]
    [InlineData("XXX")]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public void FromAlpha_UnknownCode_FindsNothing(string? alpha)
    {
        Assert.Null(TwoCheckoutCurrencies.FromAlpha(alpha));
    }

    /// <summary>The list holds thirty currencies, each found again by its own code.</summary>
    [Fact]
    public void All_HoldsThirtyCurrenciesEachFoundByItsCode()
    {
        Assert.Equal(30, TwoCheckoutCurrencies.All.Count);
        Assert.All(
            TwoCheckoutCurrencies.All,
            currency => Assert.Equal(currency, TwoCheckoutCurrencies.FromAlpha(currency.Alpha)));
    }

    /// <summary>Yen has no decimal places and the others have two, as the SDK knows them, which the amount conversion relies on.</summary>
    [Fact]
    public void MinorUnitDigits_AreZeroForYenAndTwoForTheOthers()
    {
        var currencies = TwoCheckoutCurrencies.All;

        Assert.Equal(0, PluginMoney.GetMinorUnitDigits(Assert.Single(currencies, currency => currency.Alpha == "JPY").Numeric));
        Assert.All(
            currencies.Where(currency => currency.Alpha != "JPY"),
            currency => Assert.Equal(2, PluginMoney.GetMinorUnitDigits(currency.Numeric)));
    }

    /// <summary>
    /// Every code is three capital letters and listed once, and every numeric code is three digits that no other
    /// currency has.
    /// </summary>
    [Fact]
    public void EveryCurrency_HasAUniqueWellFormedCode()
    {
        var currencies = TwoCheckoutCurrencies.All;

        Assert.All(currencies, currency => Assert.Matches("^[A-Z]{3}$", currency.Alpha));
        Assert.All(currencies, currency => Assert.Matches("^[0-9]{3}$", currency.Numeric));
        Assert.Equal(currencies.Count, currencies.Select(currency => currency.Alpha).Distinct().Count());
        Assert.Equal(currencies.Count, currencies.Select(currency => currency.Numeric).Distinct().Count());
    }
}
