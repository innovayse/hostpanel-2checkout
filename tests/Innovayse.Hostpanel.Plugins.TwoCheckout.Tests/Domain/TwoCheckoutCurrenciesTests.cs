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

    /// <summary>A currency is found by its numeric code, and an unknown or missing code finds nothing.</summary>
    [Fact]
    public void FromNumeric_KnownAndUnknownCodes()
    {
        Assert.Equal("EUR", TwoCheckoutCurrencies.FromNumeric("978")?.Alpha);
        Assert.Null(TwoCheckoutCurrencies.FromNumeric("999"));
        Assert.Null(TwoCheckoutCurrencies.FromNumeric(null));
    }

    /// <summary>A list is read in the order written, without repeats, in any case and with spaces around entries.</summary>
    [Fact]
    public void ParseList_ReadsEntriesInOrderWithoutRepeats()
    {
        var list = TwoCheckoutCurrencies.ParseList(" eur, GBP ,,EUR", out var unknown);

        Assert.Null(unknown);
        Assert.Equal(new[] { "EUR", "GBP" }, list.Select(c => c.Alpha).ToArray());
    }

    /// <summary>An empty or missing list is an empty list, not an error.</summary>
    /// <param name="text">The setting text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ,  ")]
    public void ParseList_Empty_IsEmpty(string? text)
    {
        Assert.Empty(TwoCheckoutCurrencies.ParseList(text, out var unknown));
        Assert.Null(unknown);
    }

    /// <summary>One unknown entry refuses the whole list and names that entry.</summary>
    [Fact]
    public void ParseList_UnknownEntry_RefusesTheList()
    {
        var list = TwoCheckoutCurrencies.ParseList("EUR, XXX", out var unknown);

        Assert.Empty(list);
        Assert.Equal("XXX", unknown);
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
