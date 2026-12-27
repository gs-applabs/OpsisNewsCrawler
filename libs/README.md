# Opsis shared binaries — .NET 11 / OPSIS Spectrum development

Only the current runtime contract and UI binaries are tracked here; historical versions are available through Git.

- `Opsis.UI.dll`: **exact official stable v0.7.0** from `gs-applabs/Opsis.UI-public`, source `d96d01df75d681255cb981ecb022971816c794ea`, AssemblyVersion `0.1.0.0`, FileVersion `0.7.0.0`, Git blob `f479cd7ef1e66ce2b86b8ffd2f25ce74021b9d66`. SHA-256 `1a0abf38ad63c0a3f3bf21ad08ef781cad621320c6d2e2669082027ee36a86f9`. See `Opsis.UI.manifest.json`. Published 0.31.0 remains unchanged; do not infer installer compatibility from this branch.
- `OpsisNewsCrawler.Plugin.Abstractions.dll`: **the exact** shared host ABI from `gs-applabs/Opsis` `release/2.8.0.2510/lib/OpsisNewsCrawler.Plugin.Abstractions.dll`; AssemblyVersion/FileVersion `1.0.0.0`; Git blob `7beb06349daef31ae4c80f2a47a32c7477f1e50d`.
- Text files `*.version.txt` record provenance.

**Important:** do not compile and publish the Crawler source mirror's contract DLL separately or replace only one host/plugin copy. Every dependent application, including Chronikologio, must be built and deployed against the same binary. The installer and CI reject an ABI/shared UI SHA mismatch. To upgrade either binary, pin the matching new host release and run cross-app regression and installation tests first.

The remaining flat controls originate from `gs-applabs/Opsis.UI`; the app shares only the published Windows-compatible DLL with the host. The standalone Crawler has its own palette adapter, while hosted mode never overrides the process-wide Opsis theme.
