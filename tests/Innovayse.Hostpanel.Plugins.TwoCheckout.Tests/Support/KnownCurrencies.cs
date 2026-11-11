using Innovayse.Hostpanel.Plugins.TwoCheckout.Domain;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>Lists the currencies the plugin charges in by asking the code for every three letter code, so the tests never rely on a list kept only for them.</summary>
internal static class KnownCurrencies
{
    /// <summary>Finds every currency the plugin charges in.</summary>
    /// <returns>The currencies, in the order of their alphabetic codes.</returns>
    public static List<TwoCheckoutCurrency> All()
    {
        var known = new List<TwoCheckoutCurrency>();
        for (var first = 'A'; first <= 'Z'; first++)
        {
            for (var second = 'A'; second <= 'Z'; second++)
            {
                for (var third = 'A'; third <= 'Z'; third++)
                {
                    if (TwoCheckoutCurrencies.FromAlpha(new string([first, second, third])) is { } currency)
                    {
                        known.Add(currency);
                    }
                }
            }
        }

        return known;
    }
}
