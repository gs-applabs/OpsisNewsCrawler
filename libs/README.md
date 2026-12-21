# Opsis shared binaries — .NET 11 / OPSIS Spectrum development

Only the current runtime contract and UI binaries are tracked here; historical versions are available through Git.

- `Opsis.UI.dll`: development candidate 0.7.0.0 (AssemblyVersion `0.1.0.0`), source `86e34e326175d818b8e9de756c2bc2a84fe741b6`, public delivery `55271412f29883642949f5391263da029aaf33c5`, Git blob `0a6bd61c1fa6e2de861643114b25643219552b00`, SHA-256 `84FA9CB89627AF87C28F467403C48F24EC43DB8C8D0ACA319652470B4F914737`. See `Opsis.UI.version.txt`; matches the Spectrum 3800 candidate pin. Published 0.31.0 remains on 0.6.1; do not infer release compatibility from this branch.
- `OpsisNewsCrawler.Plugin.Abstractions.dll`: **the exact** shared host ABI from `gs-applabs/Opsis` `release/2.8.0.2510/lib/OpsisNewsCrawler.Plugin.Abstractions.dll`; AssemblyVersion/FileVersion `1.0.0.0`; Git blob `7beb06349daef31ae4c80f2a47a32c7477f1e50d`.
- Text files `*.version.txt` record provenance.

**Important:** do not compile and publish the Crawler source mirror's contract DLL separately or replace only one host/plugin copy. Every dependent application, including Chronikologio, must be built and deployed against the same binary. The installer and CI reject an ABI/shared UI SHA mismatch. To upgrade either binary, pin the matching new host release and run cross-app regression and installation tests first.

The remaining flat controls originate from `gs-applabs/Opsis.UI`; the app shares only the published Windows-compatible DLL with the host. The standalone Crawler has its own palette adapter, while hosted mode never overrides the process-wide Opsis theme.
