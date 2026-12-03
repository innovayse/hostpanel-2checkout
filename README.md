# Hostpanel 2Checkout plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) |
[Discord](https://discord.gg/NfqTkyTgD)

A payment gateway plugin for [Hostpanel](https://github.com/innovayse/hostpanel), owned and published by Innovayse. Clients pay an
invoice on the hosted checkout of 2Checkout (Verifone); the plugin reports the payment to the host and refunds it on request. It is
an external plugin: a separate .NET class library that references only the published `Hostpanel.Sdk` package.

- Plugin id: `2checkout`, type `Payment`, manifest version 2.
- SDK: `Hostpanel.Sdk` **3.19.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

| Host operation | 2Checkout | Notes |
|---|---|---|
| Start a payment | A signed ConvertPlus buy link, built in the plugin, no call to 2Checkout | One dynamic product with quantity one, the invoice amount, the configured currency and the host's order number as the external reference (`order-ext-ref`). The gateway order id is that reference, `hostpanel-` followed by the order number. The order number may hold letters, digits, dots, hyphens and underscores, at most 50 characters. The return address must be `https`. The payer's e-mail address, name, phone number, billing country and language are put in the link when usable. See "The buy link" below. |
| Read the status | `GET /rest/6.0/orders/` with `ExternalRefNo` | The orders under the reference are read. `Paid` only when exactly one order is `COMPLETE` and it checks out, see "Paid" below. No order yet is `Pending`: 2Checkout creates an order only when the payer submits the payment. Orders that are all `CANCELED` or `REVERSED` are `Declined`. Everything else, and every status word the plugin does not know, is `Pending`. A payment found paid has the reference number of its order kept, see "Orders older than the search" below. A failure of the call is raised, never mapped to a state, so the host asks again. |
| Test Connection | `GET /rest/6.0/orders/?Limit=1` | The plugin reports its state through `IPluginStatus`: healthy when 2Checkout accepts the merchant code and the secret key, degraded when the buy link secret word is not saved, unavailable when the credentials are refused (401 or 403), a setting is missing or 2Checkout cannot be asked. The detail never repeats a key or a vendor text. |
| Refund | `GET /rest/6.0/orders/`, then `POST /rest/6.0/orders/{RefNo}/refund/` | A refund by amount on the one complete order that checks out. See "Refunds" below. |

Amounts: 2Checkout writes an amount in whole currency units with decimals, the host counts minor units. The conversion is exact in both
directions (`1050` is `10.50` dollars and `1050` yen). An amount that would need rounding, or that does not fit a minor unit, is not
used.

## Settings

Configured on the Integrations page after installing the plugin.

| Key | Type | Required | Meaning |
|---|---|---|---|
| `mode` | select: `test`, `live` | yes | An empty value or any value other than these is refused, so a typo or a half-configured plugin cannot reach real money. |
| `merchant_code` | text | yes | The merchant code of the account, from Integrations, Webhooks and API in the 2Checkout control panel. One to 64 letters, digits, dots, hyphens or underscores. |
| `secret_word` | secret | yes | The buy link secret word. It signs the buy links and is never part of a link. Stored encrypted by the host and never logged. |
| `secret_key` | secret | yes | The secret key of the REST API. It authenticates the status and refund calls. Stored encrypted by the host and never logged. |
| `currency` | select (30 currencies) | yes | The currency the plugin charges in by default. An empty value is refused like a wrong one; there is no default currency. |
| `additional_currencies` | text | no | Further currencies to charge in, three letter codes separated by commas (for example `EUR, GBP`). List only currencies your 2Checkout account takes for checkout. An unknown code is refused like a wrong value. The host offers 2Checkout for an invoice in the default currency or any listed one, and the buy link and the order check use the invoice currency (`PaymentInstruction.Currency`, SDK 3.19.0). |
| `refund_reason` | text | no | The reason sent with every refund. It must be one of the refund reasons of the account. Defaults to `Other`. |
| `refund_release_entries` | text area | no | Attempts of a refund that an administrator checked in the 2Checkout account and found not refunded there, one entry per line, written `refund-id@attempt` exactly as the error message shows it. A refund whose earlier attempt is recorded as started is sent again only when that attempt is listed. See "A refund that is stuck" below. |

## The buy link

The link opens `https://secure.2checkout.com/checkout/buy/` with `merchant`, `dynamic=1`, `tangible=0` and, in test mode, `test=1`,
and with these signed parameters: `currency`, `price`, `prod`, `qty=1`, `type=PRODUCT`, `order-ext-ref`, `return-url` and
`return-type=redirect`. The signature is the HMAC-SHA256 of the signed values under the secret word, as 2Checkout describes it: the
parameters sorted by name, each value written as its length in bytes followed by the value, hex encoded. The unit test of the
signature reproduces the worked example of the 2Checkout documentation. The secret word is used to compute the signature and is
not in the link, so the payer cannot change the amount, the currency or the reference.

The product name is the host's description, or `Invoice <order number>` without one. Characters that would split a product list or
break a line are replaced and the name is cut to 100 characters.

The payer's e-mail address is put in the link as `email` when the host knows a plain address (at most 255 characters, no
display name), and the language of the host as `language` when it is one of the languages the checkout is known to offer
(Bulgarian, Czech, Danish, German, Greek, English, Spanish, Finnish, French, Hebrew, Hungarian, Italian, Japanese, Dutch,
Norwegian, Polish, Portuguese, Romanian, Russian, Swedish, Turkish and Chinese; a region such as `de-AT` is ignored).
The payer's full name goes in as `name` (at most 100 characters), the phone number as `phone` (at most 30 characters) and the
billing country as `country`, the two letter code of the host in upper case. A name or a phone number with a control character
is left out, and so is a country that is not two letters. The two limits are the plugin's own, not 2Checkout's. 2Checkout does
not sign any of these parameters, so the signature is the same with or without them and a payer who edits them changes nothing
that is charged. The address, the name and the phone number are personal data and are never logged. The plugin sends no tax or
company number, no invoice lines and no template (`tpl`): the link takes one product with one price and the plugin compares the
net amount, so a line list could not be checked against what 2Checkout reports, and the template is a design decision of the
merchant. `company-name` and `fiscal-code` exist in the link, but the host gives a name that may be a company or a person and a
tax number that may be a VAT number, so neither is mapped onto them.

## Orders older than the search

The search of the orders only looks back 90 days, and 2Checkout refuses a refund of an order older than three months, so
for a payer who pays and for a refund soon afterwards the search is enough. The plugin still keeps the reference number of
the order of every payment a status read finds paid, in the plugin store under `order:<external reference>`. When the
search of a later read or refund finds no order at all, the order is read by that number (`GET /rest/6.0/orders/{RefNo}/`)
and judged by exactly the same checks as an order the search found; an answer that carries another reference number or
another external reference is not the payment's order, and a reference number 2Checkout does not know leaves the payment
pending. The entry only points at the order, so a later change of the order is always seen. A full store does not stop a
paid payment from being reported paid.

A refund does not need the search when the host holds the reference number: the host records the transaction id the plugin
reported when the payment became paid (the `RefNo`) and hands it back in `RefundInstruction.TransactionId`. The order is then read
by that number and judged by the same checks, and the search is not made. A number that points at another order, an order that
is not complete or does not check out, or a number 2Checkout does not know is refused, and the search is not tried instead. A
payment the host recorded before it kept the transaction id has none, and its refund finds the order through the search and the
kept number as before; that path can go once no such payment can be refunded any more.

## Tax

2Checkout adds tax on top of the price in the link when the account charges tax. The plugin compares `NetDiscountedPrice`,
the order value without tax and after discounts, with the invoice, so a payer who pays tax on top is still paid for the
invoice amount, and the tax is not income of the merchant and is not reconciled by the plugin. It is not a mismatch and
needs no action in the host. If your prices are meant to include tax, set the tax treatment in the 2Checkout account
instead of expecting the plugin to add it. A discount that lowers the net amount below the invoice makes the paid status
carry the lower amount, which the host refuses. `TwoCheckoutTaxTests` pins this behaviour.

## Paid

A status is `Paid` only when all of this holds for the single `COMPLETE` order:

- it has a reference number and carries the requested external reference, compared exactly;
- its merchant code is the configured one;
- `TestOrder` is true in test mode and false in live mode (an order that does not say is refused), and the search asks for test
  orders only, or real orders only, to match;
- it was paid in the default currency or one of the additional currencies (a refund uses the currency the host names for the refunded payment);
- `NetDiscountedPrice`, the order value without tax and after discounts, is a positive amount that fits the currency without
  rounding. That amount and the currency are what the host compares with its invoice.

If 2Checkout calls an order complete but any of this fails, or more than one order is complete, the status stays `Pending`, nothing
is credited and a warning naming the payment is logged. The orders are looked up in the last 90 days, which is an assumption (see
the assumptions below). A search that reports more orders than it lists, or that fills a page of 100 orders and reports no total,
is raised as incomplete, and an answer larger than 4 MiB is not read.

## Settlement

Payments settle only through the host's status reads: the host calls `GetStatusAsync`, which reads the orders of 2Checkout every
time. The plugin takes the Instant Payment Notification (IPN) of 2Checkout only as a hint that an order probably changed. The
manifest declares the `endpoints` capability and one callback route, `POST /ipn`, and no client or admin route and no external
origin.

A notification is handled in this order:

1. The signature is verified. The `SIGNATURE_SHA2_256` field must equal the HMAC-SHA256, under the API secret key
   (`secret_key`), of every other field in the order received, each written as its length in bytes followed by the value, as the
   2Checkout documentation describes. The `HASH` and `SIGNATURE_SHA3_256` fields are not part of what is signed and are not
   accepted as a signature. A notification without a valid signature is answered with status 403 and the text
   `<EPAYMENT>Error. Cannot verify signature.</EPAYMENT>`, and nothing else happens.
2. When the external reference (`REFNOEXT`) is one this plugin built (`hostpanel-` followed by an order number) and the host can
   be asked, the plugin asks the host to read that order now (`RequestOrderReadAsync`). Any other reference is ignored.
3. The notification is acknowledged with status 200 and the signed tag 2Checkout waits for,
   `<sig algo="sha256" date="yyyyMMddHHmmss">hex signature</sig>`, built from the first product id, the first product name, the notification date and the
   current time.

The status in the notification (`ORDERSTATUS`) is never used. The plugin marks nothing paid from a notification: the host then calls
`GetStatusAsync`, which asks 2Checkout for the order, and that read decides. A host that cannot be asked to read an order still gets
the notification acknowledged, and reads pending orders on its own schedule. A notification that cannot be verified because the
`secret_key` setting is missing fails as a plugin fault. Nothing of a notification, not even the order number, is logged.

## Refunds

The host calls `RefundAsync(RefundInstruction)`. 2Checkout has no idempotency key for a refund and its order does not report how much
was refunded, so `AlreadyRefundedMinor` cannot be compared with anything and is not used. The host's `RefundId` is recorded in the
plugin's own store (`IPluginStore`) instead:

Every record carries the number of the attempt it belongs to (`started;525;2` is the second attempt of a refund of 525 minor
units). The number only grows for a refund id, so an administrator's release can name one attempt and never applies to a later one.

1. The record under the refund id is read first. A started or done record for another amount is refused. A refused record sent
   nothing, so any amount may follow it. A done record answers its reference and calls nothing, even when the order has changed
   since. The host mints a new refund id when the amount of a refund changes, so a different amount asked by an administrator
   arrives under a new id, finds no record and is not protected by the record of the earlier id.
2. A record that is only started means that attempt may or may not have reached 2Checkout. Nothing is sent again: the refund is
   raised with the exact entry that releases that attempt, and an administrator checks the order in the 2Checkout account, see
   "A refund that is stuck" below. The one exception is an attempt the administrator released in the `refund_release_entries` setting.
3. Otherwise the orders are read, the one complete order that checks out is found, and the record is overwritten in one write as
   started with the next attempt number (the first attempt is 1). The refund is then posted with the amount in whole units, a fixed
   comment and the configured reason. A client error (4xx, except 408, 409 and 429) or a `false` answer is trusted to prove nothing
   was refunded (see the assumptions below), so the record is overwritten as refused, keeping the attempt number, and a retry
   sends the refund again as the next attempt, without an administrator. A timeout, a conflict, a server error, a throttled call,
   an unreadable answer, a connection cut while the answer is read and an answer from another address prove nothing, so the
   record stays started.
4. The refund is recorded as done with the reference `<RefNo>-<RefundId>` and that reference is answered. 2Checkout answers a refund
   with a bare `true` and gives no refund id, so the reference is made by the plugin.

A store that cannot be written sends nothing. If the record cannot be written after 2Checkout registered the refund, the record stays
started and a retry is refused. When the store cannot record the refusal of a refund, the store's failure is raised and the refusal
is logged first, so neither is lost. The overload without a refund id cannot be retried, so every call is a new refund and
nothing is recorded for it.

The host's HTTP client follows redirects and keeps the authentication header. The plugin therefore checks that every answer
comes from the 2Checkout API address (scheme, host and port) and refuses an answer from anywhere else unread, as a failure of
its own kind that proves nothing. A redirect that was already followed cannot be undone, so the check refuses the answer; it
does not stop the request.

On a host whose store has the advanced capabilities (`IPluginStoreAdvanced`), the first record of a refund id is written only if none
exists, so of two calls at the same moment only one starts and the other sends nothing. A refused record gets a time to live of
30 days, the longest the host allows, so refused attempts do not pile up in the host's key quota; a started and a done record never expire. A full store refuses the started record and the refund is not sent. On a plain
store two calls for one refund id at the same moment could both find no record, and the plugin relies on the host's claim lease, which
lets one attempt of a refund id run at a time. That is an assumption about the host, not something the plugin enforces.

### A refund that is stuck

A refund is stuck when its record is started and every retry fails with the message "attempt `<n>` of refund `<id>` may have
reached 2Checkout, so it is not sent again". The plugin cannot tell by itself whether 2Checkout registered the refund, because the
order does not report what was refunded. An administrator decides:

1. Open the order in the 2Checkout control panel and look at its refunds. A refund that failed is not on the host's ledger, so find
   the order by its external reference, which is the gateway order id of the payment (the `order-ext-ref` of the buy link).
2. If the refund is there, it was made, so never release the attempt. Record it in the host instead: refund the invoice as a
   Manual refund, with 2Checkout as the gateway and the refund's reference number from the 2Checkout control panel as the
   transaction id. The host holds a refund claim for a while after a failed attempt and answers that another refund of the invoice is
   in progress until it runs out, so try again later. The plugin is not asked for that refund again.
3. If the refund is not there, add the entry the message shows (`<id>@<n>`, the refund id, `@` and the attempt number) to the
   `refund_release_entries` setting, one entry per line, and save. The next retry by the host sends the refund as the next attempt and
   records it as done. The entry names that one attempt: it cannot release a later attempt and it never reopens a done record, so it
   may stay in the setting or be removed. A refund id that holds a comma, a semicolon or white space cannot be listed, so an unclear
   attempt of such a refund can only be settled with a Manual refund.

The plugin never releases a record by itself, because a refund registered but not recorded and one never sent look the same.

The plugin does not implement `IPaymentCancelPlugin`: a link nobody pays creates no order and needs no call.

## Install

1. Download the signed ZIP from the plugin page on the plugin marketplace and check it against the `.sha256` file.
2. Add the public key of the release to the host: `PluginSigning__OperatorKeys__0__KeyId` and
   `PluginSigning__OperatorKeys__0__PublicKey` (the key id and public key are published with the download). A package
   signed with an unknown key is refused with `PLUGIN_SIGNATURE_KEY_UNKNOWN`.
3. In Hostpanel open Settings, Plugin Manager, Install Plugin and upload the ZIP. Restart from the banner.
4. Open Integrations, the 2Checkout card, enter the merchant code, the secret word and the secret key, choose test first, save and enable.
5. Optional, so that the host reads a payment as soon as it is paid: in the 2Checkout control panel, under Integrations, Webhooks
   and API, set the IPN URL to the address the host serves the callback routes of this plugin under, followed by `/ipn`. That
   address has the form `https://<panel host>/api/plugins/2checkout/callback`. Without it the host still reads the payment on its
   own schedule. The IPN URL is one per account, so an account shared with another integration needs that integration to accept
   the same notifications.

## Testing with test orders

Needs a 2Checkout account with the merchant code, the buy link secret word and the API secret key. Set `mode` to `test`, create an
invoice in the configured currency, pay it with a 2Checkout test card, return to the panel, and check that the invoice is paid and
the Gateway Transaction Log shows the order number. Then refund from the admin invoice and check the refund on the order in the
control panel.

## Development

```bash
dotnet restore Innovayse.Hostpanel.Plugins.TwoCheckout.sln
dotnet build Innovayse.Hostpanel.Plugins.TwoCheckout.sln -c Release
dotnet test Innovayse.Hostpanel.Plugins.TwoCheckout.sln -c Release
```

The tests run against a fake HTTP handler that answers canned 2Checkout JSON, a fake plugin store and a fixed clock, so they need no
network and no credentials. They cover the signature against the documented example, the buy link, the authentication header, the
search, every check of a paid order, the refund record and its retries, the notification and its signature, configuration, the layer rules, and that `plugin.json` reads
as the SDK manifest, names the entry point and declares exactly the settings the code reads.

Layout:

```
src/Innovayse.Hostpanel.Plugins.TwoCheckout/
  Domain/            currencies, amounts, signatures (buy link, API, notification), buy link, order checks, refund record, enums
  Application/       TwoCheckoutPaymentGateway (the entry point), status mapping, the notification, Configuration/ (setting keys),
                     Exceptions/ (the vendor failure), Interfaces/ITwoCheckoutApi (the port)
  Infrastructure/    TwoCheckoutApiClient, request bodies, endpoints, Dtos/ (2Checkout JSON), Configuration/ (client options)
  plugin.json        the manifest shipped in the package
  assets/icon.png    the plugin icon named by "icon" in plugin.json (the official square app icon, a PNG of at most 256 KiB)
screenshots/   the cover and three screenshots the marketplace shows (WebP, 1600 by 1000, at most 2 MiB each), shipped in the package
design/        the editable SVG source of each image (not packaged)
tests/Innovayse.Hostpanel.Plugins.TwoCheckout.Tests/   mirrors src/, plus Architecture/ and Support/
rules/                                                 the house rules for this repository (start with rules/README.md)
.github/workflows/                                     ci.yml, release.yml
```

See `CONTRIBUTING.md` and `rules/`. In short: XML documentation on every type and member including private ones and tests,
braces on every block, one type per file, closed value sets are enums, and a secret is never logged or put in an exception
message.

## Signing and release

The package is signed with an Ed25519 key that belongs to Innovayse. The private key exists only as a secret of the
protected `release` environment of this repository; it is never in the repository, in a log or on a branch workflow.
The steps, the one-time setup and the marketplace upload are described in `rules/plugin.md` and in the header of
`.github/workflows/release.yml`.

1. Raise `<Version>` in the project file and `version` in `plugin.json` to the same number, and add a `CHANGELOG.md` section
   headed `## [X.Y.Z]` with at least 10 characters of notes.
2. Merge to `main` once `ci.yml` is green.
3. Push the tag `vX.Y.Z` on the merged commit. `release.yml` checks the versions, builds and tests, waits for a reviewer to
   approve the `release` environment, signs `Innovayse.Hostpanel.Plugins.TwoCheckout.dll`, `plugin.json`, `CHANGELOG.md` and
   `assets/icon.png` and the `screenshots/` images, publishes `hostpanel-2checkout-X.Y.Z.zip` with its SHA-256 as a GitHub release and
   uploads the same zip to the plugin marketplace. The plugin id `2checkout` must already exist under the official publisher.

## Decisions and what is not built

- **The refund journal and the `refund_release_entries` setting stay, as known debt.** The journal is a workaround for the
  missing idempotency key of a refund. 2Checkout does expose refund records: `GET /rest/6.0/refunds/?RefNo=<RefNo>` answers
  a page of records with `RefundId`, `Amount`, `Currency` and a `Status` (`PENDING`, `APPROVED`, `PROCESSED`, `REJECTED`,
  `CANCELLED`), and the SDK allows a gateway that can read the refunded total to skip a refund that already happened. The
  journal can be replaced by that read, but its safety rests on details the documentation leaves open (which statuses
  count as money returned, how a partial refund is paged, how soon a registered refund shows) and that cannot be checked
  without a 2Checkout account, so the plugin keeps the record it can prove and does not move money on a guess.
- **The IPN only prompts a read, and the License Change Notification and fraud or dispute events are not built.** The SDK gives
  a callback no way to settle a payment and has no held or dispute state, so a notification can only make the host read an order
  sooner, and the status read stays the one place that decides.
- **More than one currency is built** on `PaymentInstruction.Currency` and `RefundInstruction.Currency` (SDK 3.19.0): the default
  currency plus the `additional_currencies` setting. A host older than 3.19.0 sends no currency and the default one is used.
- **A reversed payment is reported.** When a status read first saw a payment paid (the plugin keeps its order number) and the
  orders now read as canceled or reversed, the status is `Reversed` and the host reopens the invoice after its own read. A
  chargeback does not change the order status in the REST API (2Checkout reports it in the notification fields
  `CHARGEBACK_RESOLUTION` and `CHARGEBACK_REASON_CODE`, with the order still `COMPLETE`), and a refund made in the 2Checkout
  control panel shows as `REFUND`, so neither is detected; the plugin does not guess them.
- **Saved methods for renewals are not built, and cannot be built cleanly.** A ConvertPlus buy link never hands the plugin a
  stored payment method; a charge by a previous order (`PREVIOUS_ORDER`) goes through the JSON-RPC order API with full billing
  details and the payer's IP, and needs the account's recurring setup. That is a second integration, not a variation of this
  one, and cannot be proved without a live account.
- **The signature that 2Checkout appends to the return address is not verified.** The order lookup decides the status, so
  it would add little.

## Assumptions to verify in the test account

The behaviour below follows the published 2Checkout documentation and has been tested only against canned answers, because the
plugin was written without a 2Checkout account. Confirm it with test orders before going live:

- The buy link accepts `type=PRODUCT` and `tangible=0` for a dynamic product, and the parameters that are not signed (`merchant`,
  `dynamic`, `tangible`, `test`) are accepted unsigned. The documentation shows `digital` as the type in its signature example and
  `PRODUCT`, `SHIPPING` and `TAX` in its parameter list.
- `test=1` creates an order that the API reports with `TestOrder` true, and a real order is reported with `TestOrder` false.
- The orders search finds an order of a ConvertPlus link by `ExternalRefNo`, the value of `order-ext-ref` comes back as
  `ExternalReference`, `IncludeTestOrders` and `StartDate` work as documented, and a page of 100 orders is accepted. The plugin
  raises a list that reports more orders than it holds.
- The search items carry `RefNo`, `Status`, `MerchantCode`, `Currency` and `NetDiscountedPrice` as documented for the order object,
  `RefNo` as text and `NetDiscountedPrice` as a number or a numeric string.
- The link price is the net price, and 2Checkout adds any tax on top, so `NetDiscountedPrice` equals the invoice amount. With a
  discount, or an account that works with tax inclusive prices, the amount differs from the invoice, the host refuses the paid
  status and the invoice stays unpaid.
- A refund by `amount`, `comment` and `reason` without line items is accepted for a full and a partial refund; the documentation
  marks the items as required for partial refunds in some places. A refused refund is raised and nothing is recorded as done.
- The reason `Other` exists in the account. Adding custom refund reasons replaces the default ones, so `refund_reason` must then name
  one of them.
- A refund needs a complete order that is at most three months old, and the answer to a registered refund is `true`.
- A refund call that 2Checkout answers with a client error (4xx) other than 408, 409 and 429, or with `false`, changed nothing
  there. This is the one assumption that lets a retry go out without an administrator, as the next attempt. 408 (timeout),
  409 (a conflict, which can mean the request is already in progress) and 429 (throttled) are not trusted and block the retry
  like a server error. If a 4xx can leave a refund registered, the automatic retry could refund twice, so confirm it with test
  orders before going live.
- The search window of 90 days is the plugin's own choice, not a documented limit, and it only approximates three months, which are
  89 to 92 days. It rests on two pages of the 2Checkout
  documentation: the orders search page (`https://docs.2checkout.com/api-reference/reference/order`) says that without a start date
  only the last seven days are returned, and the refunding an order page
  (`https://docs.2checkout.com/get-started-with-the-2checkout-api/get-started-with-the-2checkout-api/authentication-and-use-cases/2checkout-api-use-cases/refunding-an-order`)
  says an order must not be older than three months to be refunded. A payer who pays a link later than 90 days after the payment
  was started is not found.
- `Pagination.Count` of a search answer is the total number of matching orders across all pages, and the `Limit` parameter is honoured
  up to 100 orders per page. The plugin raises a full page with no total and a total larger than the list it holds.
- On a host without the advanced store capabilities, the host serialises the attempts of one refund id with its claim lease, because the plain plugin store cannot compare and set.
- The plugin-wide store is available to the plugin from the host. A refused refund record expires after 30 days where the host supports a time to live; a started and a done record never expire.
- `email` and `language` are parameters of the buy link that are not signed, `language` takes the lower case two letter
  codes listed under "The buy link", and a code the checkout does not offer is ignored without failing the link.
- `name`, `phone` and `country` are parameters of the buy link that are not signed, and `country` takes a two letter code; a
  value the checkout does not take is ignored without failing the link. The lengths of 100 and 30 characters are the plugin's own.
- The IPN is signed with the API secret key, not the buy link secret word, and the length of a value in the signed string is its
  length in bytes (UTF-8), as for the buy link. The documentation shows the length of a value but does not say whether it counts
  bytes or characters, and the two agree for plain ASCII values; confirm it with a test notification that carries an accented
  character.
- The IPN URL of the account is the callback address of the host with `/ipn`, the host forwards the posted form as the
  body of the call, and the `<sig>` acknowledgement with a 200 is the answer 2Checkout waits for (the documentation shows it;
  the status of a refused notification is the plugin's own choice). Confirm both with a test order.
- `GET /rest/6.0/orders/{RefNo}/` answers one order in the same shape as an item of the search, and answers 404 for a
  reference number it does not know. `GET /rest/6.0/orders/?Limit=1` answers an order list for valid credentials and 401
  or 403 for refused ones.
- Every currency in the `currency` and `additional_currencies` settings is accepted by your account for checkout, with two decimal places except the yen.

## Brand assets

The 2Checkout name and logo belong to Verifone. The icon in `src/Innovayse.Hostpanel.Plugins.TwoCheckout/assets/icon.png` is the official
square 2Checkout app icon, a PNG taken from the 2Checkout website and used unaltered, so it stays readable at small sizes and on dark
backgrounds. The images under `design/` and `screenshots/` show the 2Checkout logo as published on the 2Checkout documentation site,
`https://docs.2checkout.com/`, with its shapes and colours unchanged (the lined logo, `Structure=Lined, Color=Negative.svg`, for a dark
background): `https://2208865902-files.gitbook.io/~/files/v0/b/gitbook-x-prod.appspot.com/o/organizations%2FuOpE0pwQaikBOHcfkMgY%2Fsites%2Fsite_hKgds%2Flogo%2F1COTQkxs73ExpvU821Kz%2FStructure%3DLined%2C%20Color%3DNegative.svg?alt=media`.
All are used only to identify the integration.
This plugin is made and published by Innovayse.

## Security

- The secret word and the secret key are `Secret` settings, kept out of logs, exception messages, links and `ToString`.
- Responses from 2Checkout are never copied into errors: a failure carries the operation, the reason, the HTTP status and the error
  code only, and the error code is kept only when it is 1 to 64 capital letters, digits and underscores.
- A failure never carries the exception that caused it, because the text of a transport exception can name the upstream
  host and port. The log names only the type of the exception.
- An answer is read up to 4 MiB, never more. One that announces more in its `Content-Length` header is refused before
  its body is read, and one that announces nothing, or less, is counted as it arrives and abandoned past the limit. A
  call that takes longer than 30 seconds is a transport failure.
- The merchant code and the order number are checked to be plain words before they are used in a header or a link, and ids are
  escaped before they are put in a path or a query.
- Report vulnerabilities privately to Innovayse; do not open a public issue with credentials in it.
