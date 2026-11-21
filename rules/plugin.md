# The plugin

> **Required:** every member documented, every block braced, every change tested.
> [documentation.md](documentation.md) · [code-style.md](code-style.md) · [testing.md](testing.md)

This repository holds one Hostpanel payment plugin, published by Innovayse. The plugin contract
is the `Hostpanel.Sdk` NuGet package, pinned to one released version in
`Directory.Packages.props`. Move the pin deliberately, with a `CHANGELOG.md` entry.

## Layout

```
src/Innovayse.Hostpanel.Plugins.<Name>/
  plugin.json                  the manifest the host reads
  Domain/                      pure rules and value types: amounts, currencies, identifiers, statuses
    Enums/                     the enums, with explicit values where they are stored or sent
  Application/                 the entry point (<Name>PaymentGateway) and the behaviour it orchestrates
    Configuration/             setting keys and other names the entry point reads or answers with
    Exceptions/                typed vendor failures, which the ports throw and the entry point handles
    Interfaces/                ports: the calls the plugin makes to the vendor, as I<Name>Api, and the services
                               it needs from the outside
  Infrastructure/              everything that touches the outside world, the adapters of the ports
    Configuration/             client options
    Dtos/                      the vendor's JSON shapes, mapped to Domain types before they leave
tests/Innovayse.Hostpanel.Plugins.<Name>.Tests/   mirrors src/, plus Architecture/ and Support/
```

Dependencies point inward only: Infrastructure may use Application and Domain, Application may
use Domain, Domain uses nothing of ours. The entry point is the one Application class allowed
to name Infrastructure, and only to construct the adapters it hands to its ports (the API client
with its options), because the host creates the plugin and the plugin has to compose itself. Setting keys and the vendor failure type live in Application, so the entry point needs nothing else from
Infrastructure. This differs from the sibling gateway plugins, which keep them in Infrastructure, on purpose: here the
refund flow (`TwoCheckoutRefunds`) and the search for the order of a payment (`TwoCheckoutPaidOrders`) are Application
services of their own, and the refund flow reads the setting key of the release entries and decides its record from the
vendor failure (a definite refusal proves nothing was refunded). Only the entry point may name Infrastructure, so a
service in Application cannot take either from there. The entry point reads the settings and delegates; it holds no
refund orchestration. `Architecture/LayerDependencyTests`
enforces this.

## The manifest (`plugin.json`)

- `id` is the plugin id: lower case, digits and single hyphens, never changed after release.
- `author` is `Innovayse`. `type` is `Payment`. `sdkVersion` is the plugin contract level the host checks, `"1.0"`; it is not the version of the
  `Hostpanel.Sdk` package the plugin builds against, which is pinned in `Directory.Packages.props`.
- `entryPoint` is the full name of the gateway class,
  `Innovayse.Hostpanel.Plugins.<Name>.Application.<Name>PaymentGateway`, and must be updated if the class moves.
- The one webhook is 2Checkout's Instant Payment Notification, `POST /ipn` under `api.callbacks` with the `endpoints` capability, received through `IPluginEndpoints` and answered with `PluginReply.Raw` as plain text. It only prompts the host to read an order (`RequestOrderReadAsync`) after its signature is verified: the status always reads the vendor's own state, and a notification never settles a payment. It has no permission and is not streaming; `PluginManifestTests` checks both.
- `settings` declares every setting the code reads. A secret setting has `"type": "secret"`; the host
  stores it encrypted and never shows it again. `PluginManifestTests` fails when the code reads a
  key the manifest does not declare.
- `version` equals `<Version>` in the project file and the release tag, without the `v`.

## What a plugin may and may not do

- **Never carry the host's assemblies.** The SDK and the HTTP factory package are referenced with
  `ExcludeAssets="runtime"`: the host already loads them, and a second copy breaks every cast.
  The host also refuses a package holding an assembly it reserves. The package holds exactly
  the plugin assembly, `plugin.json`, `CHANGELOG.md`, `assets/icon.svg` (the icon the manifest names) and the `screenshots/` images before signing.
- **Read settings through `IConfiguration` only**, through the keys in `*ConfigKeys`. The host
  hands the plugin a configuration containing its own settings and nothing else.
- **Never log or report a credential, a token, a card detail or a vendor response body.**
- **Treat the vendor's redirect or callback as a hint.** The payment status is decided by asking
  the vendor, or by a callback verified with the vendor's signature, never by the parameters of
  a return address.
- **Never move money on an unverified request.** A webhook or callback without a valid signature
  is refused.
- **No outbound call except to the vendor's own hosts.** An address the vendor returns is checked
  against the vendor's host before the payer is sent to it.
- **No external product names, internal system names or real merchant data** in code, comments,
  fixtures or documentation.

## Signing and release

An uploaded package carries a detached Ed25519 signature, `plugin.sig`, at its root. The host
verifies it at install and before load against the public keys its operator trusts. The
private key never enters this repository, a pull request or a developer machine.

1. Bump `<Version>` in the project file, `version` in `plugin.json`, and add a `CHANGELOG.md` section headed `## [X.Y.Z]` with at least 10 characters of notes: the file ships inside the package, the marketplace shows that section as the release notes, and the release stops without it.
2. Merge to `main`; `ci.yml` must be green (build with warnings as errors, tests, package check).
3. Push the tag `vX.Y.Z`. `release.yml` verifies the tag equals the project and manifest versions,
   builds and tests, then stops at the protected `release` environment, which needs a reviewer.
4. After approval the job stages the two files, builds the signer from a pinned commit of the
   public Hostpanel repository (`HOSTPANEL_SIGNER_REF`), signs the folder with the environment
   secrets `PLUGIN_SIGNING_KEY` (the base64 of the 32-byte private key) and
   `PLUGIN_SIGNING_KEY_ID`, zips `plugin.json`, the assembly and `plugin.sig`, and attaches the
   zip and its SHA-256 to a GitHub release.
   The `publish` job then uploads that same zip, downloaded from the release, to the plugin
   marketplace with `HOSTPANEL_PLUGINS_API_KEY`; a re-run reuses the release and never signs twice.
5. Operators add the public key under the host's `PluginSigning:OperatorKeys` (key id and the
   base64 of the 32-byte public key), then upload the zip on the Plugins page.

The signer is pinned to a commit, never a branch, so the tool that touches the key cannot change
under a release. The signing format is the host's own; a plugin repository never reimplements it.
Removing a trusted key is the only revocation today, and an older signed version stays
installable for as long as its key is trusted.
