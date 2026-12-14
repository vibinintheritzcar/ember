# Signing and auto-update architecture (investigation)

**Status:** investigation only. No signing or updater code is added in the session-continuity batch.  
**Decision:** keep the current **opt-in manifest check + manual download** for this month. Do not add a self-updater until signing and rollback are solid.

## Current state

- Portable framework-dependent Windows build; `Ember-win-x64.zip` contains `Ember.exe` and dependencies.
- `Settings → Check for updates` sends one HTTPS GET to `ember.ritzcar.dev/version.json`, falling back to GitHub Releases; it only displays a message and points to the site. It does not download or replace files.
- The executable is unsigned. SmartScreen warns on first run; the README already tells friends to expect it.
- Releases are published to GitHub Releases and the static site/Cloudflare host.

## Why signing matters

- **Trust:** users can verify the publisher and that the binary was not modified.
- **SmartScreen:** reputation is tied to the signing identity; unsigned binaries and new certificates start with warnings.
- **Update integrity:** a future updater must verify a signature before replacing a running application.
- **Distribution:** some managed environments block unsigned executables.

## Signing options

All prices are estimates; obtain current quotes and legal/identity requirements before committing.

| Option | How it works | Approx. cost | Pros | Cons |
|---|---|---|---|---|
| OV code-signing certificate | Identity-validated certificate, usually on a hardware token/HSM; sign `Ember.exe` and the zip/installer | ~$200–$500/year (token/HSM may be extra) | Broad compatibility; standard `signtool` flow | SmartScreen reputation still has to accumulate; private key handling and renewal |
| EV code-signing certificate | Extended validation, hardware token/HSM | ~$300–$700/year | Historically faster SmartScreen reputation | Higher cost/friction; still not a guarantee |
| Azure Trusted Signing | Microsoft cloud signing service; identity validation, then CI signs | Roughly $10/month for the basic tier (verify current pricing/eligibility) | No USB token in CI; short-lived certs; good GitHub Actions integration | Requires Azure identity validation and a Microsoft account/tenant; availability/region constraints |
| SignPath / OSS signing programs | Free or discounted signing for eligible open-source projects | Free/discounted if eligible | Low cost; CI integration | Eligibility and queue/process constraints; not guaranteed |

**Minimum viable signing setup**

1. Choose an identity (individual or organization) and complete validation.
2. Sign both `Ember.exe` and the packaged zip/installer during `tools/package.ps1` or a release workflow.
3. Timestamp every signature (RFC 3161) so signatures remain valid after certificate expiry.
4. Store the private key in an HSM/Azure Trusted Signing; never in the repository or a plain GitHub secret.
5. Run `signtool verify /pa /v Ember.exe` and verify the zip checksum in the release notes.
6. Publish the SHA-256 of the zip and the signing certificate thumbprint on the site/release.

**Estimated effort:** 1–3 developer-days for certificate/identity setup and CI signing, plus waiting time for validation; certificate cost as above. SmartScreen reputation is not instant for OV.

## Update architecture options

| Option | User experience | Security | Effort | Recommendation |
|---|---|---|---|---|
| **A. Current:** manifest check + open download page | One click to check; user downloads/installs manually | Low complexity; no code replacement | Already done | Keep for this month |
| **B. Check + download signed zip + verify hash, then open the folder** | One click downloads; user extracts/replaces | Better integrity; no automatic replacement | 1–2 days | Good next step after signing |
| **C. Self-updater:** download signed installer/zip, verify signature + hash, close app, atomic replace, restart | Seamless | Must handle partial downloads, locks, rollback, permissions, version downgrade, signature failure | 5–10 days + ongoing maintenance | Only after signing and a clean release process |
| **D. Framework updater** (Velopack/Squirrel/NetSparkle/MSIX App Installer) | Seamless; installer handles deltas/rollback | Depends on framework and signing | 5–15 days integration + packaging changes | Evaluate Velopack/NetSparkle when signing exists; MSIX changes distribution/identity |
| **E. Store distribution** (Microsoft Store/MSIX) | Store handles updates | Strong package identity/signing | Store onboarding, packaging, policy constraints | Not aligned with portable zip friends; consider later |

### Required properties of any updater

- HTTPS-only, fixed hosts, no user-supplied update URL.
- Signed manifest and signed payload; verify signature **and** SHA-256 before executing.
- Explicit version monotonicity and channel (stable/beta); refuse downgrades unless user asks.
- Atomic staging and rollback: never leave a half-replaced install.
- Preserve `%LOCALAPPDATA%\EmberPoE2` data; never overwrite user settings/chats/inventory.
- No admin rights; install per-user or portable folder.
- Clear user consent and release notes; no silent downloads over metered connections.
- Rate-limit/backoff and an offline path.
- Kill switch/rollback plan if a release is bad.
- Log update actions locally and expose failures.

## Security implications

- A signing private key is a high-value asset. Use an HSM/cloud signing service, least-privilege CI, short-lived credentials and audit logs. Do not sign arbitrary pull-request builds.
- An updater is remote code execution by design. A compromised manifest/site must not be enough; require a signature from the publisher.
- Verify the signature at install and at launch where practical.
- Keep the update manifest and release assets on HTTPS; GitHub/Cloudflare compromise is still a risk, hence signatures.
- Publish checksums and certificate details; users can verify independently.
- Do not auto-run a downloaded file from a browser; stage and verify first.
- Keep the app's no-admin, no-game-interaction posture; an updater must not require elevated privileges for a per-user install.

## Distribution requirements

- GitHub Releases and the Cloudflare-hosted site must agree on version/tag and asset names.
- Release notes should state supported OS/runtime (.NET 10 Desktop Runtime), SmartScreen expectations and the SHA-256.
- A stable download URL (`/downloads/Ember-win-x64.zip`) and a version manifest (`/version.json`) are already in place.
- If using Azure Trusted Signing, the CI identity/tenant and signing account must be documented and access-controlled.
- Bump `<Version>` in `Ember.csproj`, `site/version.json` `tag_name`, package, release, deploy, and verify both update sources.

## Recommended sequence

1. **This month:** keep manual/opt-in check; document SmartScreen and checksums; no updater.
2. **Next release cycle:** obtain a signing identity (Azure Trusted Signing or OV certificate), sign the exe/zip in CI, publish SHA-256, verify on a clean Windows VM.
3. **After signing is stable for a release or two:** add option B (download + verify + open folder), still user-driven.
4. **Only then:** evaluate option C/D with rollback, signature verification and a staged rollout. Budget 5–10 dev-days plus ongoing release maintenance.
5. Revisit Store/MSIX only if distribution strategy changes.

## Acceptance criteria for a future updater

- Clean Windows VM, no admin: install, update, rollback, uninstall all work.
- Tampered manifest/payload is rejected before execution.
- Failed download/interrupted install leaves the previous version runnable.
- User data is untouched; version/channel is visible.
- Update source fallback works offline/with GitHub rate limits.
- Signed binary passes `signtool verify`; zip hash matches release notes.
- No secrets in logs; update actions are local-only unless the user clicks download.
