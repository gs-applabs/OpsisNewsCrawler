# R4.1 merge pass 02 — canonical Crawler candidate
Base 7def4b14e28d8f061528980e732196d6e0d681c5; contributing legacy branch 0eb99a87420dc76ce3185782cca3f7c41126d8d4.

First functional reconciliation: port the metadata discovery capability to the canonical KombosAssistant (no second client), using an explicit Check connection action, 3-second deadline, loopback-only bearer, 64 KiB response bound, selected route match, cancellation and stale-completion protection. Four strings in all 14 locales. No provider completion, price or portfolio payload. Route advertisement does not certify upstream provider availability. Existing price and weather checkpoint classes, quote backoff, keyboard compatibility, protected-token storage and stronger ReadLater concurrency guards retained.

Legacy R4 branch ancestry remains open until its transactional settings-save behavior, locale semantics and existing regression assertions are reconciled. Other divergent branches remain pending. No new test execution or production merge. Single active candidate; old branches retained.
