# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.4.0]

### Added

- More than one currency. The new `additional_currencies` setting lists further currencies (three letter codes, comma separated)
  next to `currency`. The plugin accepts an invoice in any of them (`AcceptsCurrency`), builds the buy link in the invoice
  currency (`PaymentInstruction.Currency`), reads a paid order in any accepted currency and reports that currency to the host, and
  refunds in the currency the host names (`RefundInstruction.Currency`). An unknown entry is refused like a wrong value. A host
  older than 3.19.0 sends no currency, and the default one is used.
- A payment that an earlier read saw paid and whose orders now read as canceled or reversed is reported as
  `GatewayPaymentState.Reversed`, so the host can reopen the invoice.

### Changed

- The plugin is built on `Hostpanel.Sdk` 3.19.0; `sdkPackageVersion` is 3.19.0 and `minHostVersion` is 0.12.0, the first host
  release that uses these members.
- The README records why saved methods, chargeback detection and the check of the return signature are not built.

## [1.3.2]

### Fixed

- `minHostVersion` is now 0.10.0, the first host release that ships Hostpanel.Sdk 3.11.0. The marketplace refuses a
  package whose minimum host is older than that, so the earlier value of 0.8.0 could not be published.

## [1.3.1]

### Changed

- The listing icon is now the brand's official square app icon instead of a wide wordmark, so it stays readable at small sizes and on dark backgrounds.

## [1.3.0]

### Added

- A refund reads the order by the reference number the host recorded when the payment became paid
  (`RefundInstruction.TransactionId`) and no longer needs the search of the orders, which only looks back 90 days. The order is
  judged by the same checks as before; a number that points at another order, an order that is not complete or does not check
  out, or a number 2Checkout does not know is refused, and the search is not tried instead. A payment the host recorded before it
  kept the transaction id is refunded through the search and the kept number as before; that path can be removed once no such
  payment can be refunded any more.
- The buy link carries the payer's name (`name`), phone number (`phone`) and billing country (`country`) when the host knows them
  and they are usable. None of them is signed, so the signature is unchanged, and none of them is logged. A tax number, company
  name and invoice lines are not sent.
- The Instant Payment Notification of 2Checkout is accepted at the callback route `POST /ipn`, declared with the `endpoints`
  capability. The notification is verified with its `SIGNATURE_SHA2_256` signature under the API secret key. For an order of the
  host the plugin asks the host to read that order now, and answers with the signed acknowledgement tag; a notification that does
  not verify is refused with status 403. The status in a notification is never used and nothing is marked paid from it: the status
  read decides. Set the IPN URL in the 2Checkout control panel to enable it, as the README describes; without it the host reads
  payments on its own schedule as before.

## [1.2.0]

### Changed

- `minHostVersion` is now 0.8.0, the first host release that ships `Hostpanel.Sdk` 3.11.0. The plugin uses `PluginMoney` from the SDK, which a host with an older SDK does not have, so it would fail on such a host.
- The plugin is built on `Hostpanel.Sdk` 3.11.0.
- The digits of an amount are written and read by the SDK's `PluginMoney`, so the plugin no longer carries its own minor unit arithmetic or the number of decimals kept on each currency. What is 2Checkout's own stays: the amount is a decimal number on the wire and must be above zero. Amounts are written and read as before, and a refund amount may now carry the currency's trailing zero (`10.50` instead of `10.5`), which is the same number.

## [1.1.0]

### Added

- Test Connection through `IPluginStatus`: the plugin asks 2Checkout for the first order of the account with the saved
  merchant code and secret key, and reports healthy, degraded (the buy link secret word is not saved) or unavailable
  (credentials refused, a setting missing, 2Checkout not reachable).
- The buy link carries the payer's e-mail address (`email`) and the language of the host (`language`) when they are
  usable. Neither is signed by 2Checkout, so the signature is unchanged.
- The reference number of the order of a paid payment is kept in the plugin store when a status read first sees the
  payment paid. When the search of the orders, which looks back 90 days, finds nothing, the order is read by that number
  and judged by the same checks, so later reads no longer depend on the lookback.
- Unit tests for the new calls, the buy link details, the kept order, the tax behaviour and the paths.

### Changed

- The refund flow moved out of the gateway into its own Application service, `TwoCheckoutRefunds`, and the search for the
  order of a payment into `TwoCheckoutPaidOrders`; the gateway reads the settings and delegates. Refund behaviour is
  unchanged.
- An empty `currency` setting and an empty `mode` setting are refused like a wrong value. The silent fallbacks to US
  dollars and to test mode are removed.
- `rules/plugin.md` now says that `sdkVersion` is the plugin contract level (`1.0`), not the version of the SDK package,
  and states why the setting keys and the vendor failure type stay in the Application layer here.
- The README records the tax behaviour (the net amount is compared, tax on top is not reconciled), the known debt of the
  refund journal and the refunds endpoint that could replace it, and what is not built and why: webhooks, more than one
  currency, saved methods and the check of the return signature.

## [1.0.1]

### Changed

- Built against `Hostpanel.Sdk` 3.7.0 (the pin moved from 3.5.0).
- The API client uses the SDK `PluginHttp` for the bounded call with its deadline, the bounded read of the body and the
  check of the host that answered, and no longer keeps its own copies. A refused or dropped connection, a call past its
  deadline, a body over 4 MiB and an answer from another address arrive as a `PluginHttpException` and are mapped to the
  plugin's own failure kinds in one place. The tests drop those of the removed helpers and add
  `PluginHttpContract.AssertRedirectIsNotFollowedAsync`.
- The refund journal uses `IPluginStoreAdvanced` when the host has it: the first record of a refund id is written with
  `SetIfAbsentAsync`, so two refunds with one id cannot both start, and a refused record gets a time to live of 30 days.
  A started and a done record never expire, so a repeated refund id is always recognised. A full store refuses the
  started record and no refund is sent. A host without that capability keeps the plain writes.
- A failed call no longer carries the exception that caused it, because the text of a transport exception can name the
  upstream host and port. The log keeps only the name of the fault, and the failure shows the operation, the
  reason, the HTTP status and the error code only.
- The 30 second limit on a call to 2Checkout is measured on the injected clock instead of the real one.
- An answer that announces more than 4 MiB in its `Content-Length` header is refused before its body is read. A body
  that announces nothing, or less, is still counted as it arrives and abandoned past 4 MiB.
- The `.editorconfig` no longer carries the SDK container note and the migrations section copied from the host.

## [1.0.0] - 2026-11-12

### Added

- First release: a 2Checkout (Verifone) payment gateway built on `Hostpanel.Sdk` 3.5.0.
- Start a payment: a signed hosted ConvertPlus buy link for one dynamic product, with the host's order number as the external reference. The amount, currency and reference are signed with the buy link secret word, which is never part of the link.
- Read the status from the REST API 6.0 orders search, authenticated with the `X-Avangate-Authentication` header. A payment is paid only when exactly one complete order carries the requested reference, the configured merchant code, the test or real flag of the mode, the configured currency and a positive amount that fits the currency without rounding. Anything unclear stays pending with a warning.
- Refunds by amount on the complete order. The host's refund id is recorded in the plugin store before and after the call, so a retry never refunds twice and an unclear earlier attempt is raised without sending anything.
- A refund recorded as started that an earlier attempt left unclear is sent again only when an administrator lists that attempt (`refund-id@attempt`) in the `refund_release_entries` setting after checking the order in the 2Checkout account.
- A refund that 2Checkout definitely refused (a client error other than 408, 409 and 429, or a `false` answer) is recorded as refused and the next retry sends it again as the next attempt, without an administrator. Everything unclear, including a conflict, an answer from another address and a connection cut while the answer is read, keeps the started record and blocks the retry.
- An answer from any address other than the 2Checkout API, such as the target of a followed redirect, is refused unread.
- The overload of the refund without a refund id keeps no record in the plugin store.
- The error code of a failed call is kept only as a plain code of capital letters, digits and underscores, an answer is read up to 4 MiB, and a full page of orders with no total is raised as incomplete.
- No webhook: payments settle through the host's status polling, which reads 2Checkout's own state each time.
- Settings: mode (test or live), merchant code, buy link secret word, API secret key, currency and refund reason, with English, Russian and Armenian labels.
- Marketplace listing: a cover and three screenshots in `screenshots/`, with their editable sources in `design/`.
- The plugin icon, the cover and the screenshots use the 2Checkout logo from the 2Checkout documentation site, with its shapes and colours unchanged.
