# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.1]

### Changed

- Built against `Hostpanel.Sdk` 3.7.0 (the pin moved from 3.5.0).
- The API client uses the SDK `PluginHttp` for the bounded call with its deadline, the bounded read of the body and the
  check of the host that answered, and no longer keeps its own copies. A refused or dropped connection, a call past its
  deadline, a body over 4 MiB and an answer from another address arrive as a `PluginHttpException` and are mapped to the
  plugin's own failure kinds in one place. The tests drop those of the removed helpers and add
  `PluginHttpContract.AssertRedirectIsNotFollowedAsync`.
- The refund journal uses `IPluginStoreAdvanced` when the host has it: the first record of a refund id is written with
  `SetIfAbsentAsync`, so two refunds with one id cannot both start, and a done or refused record gets a time to live of
  30 days, so the journal does not grow into the quota. A started record never expires. A host without that capability
  keeps the plain writes. A refund id repeated more than 30 days after it finished is no longer recognised.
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
