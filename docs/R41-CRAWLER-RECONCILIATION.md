# R4.1 branch reconciliation

The 77-branch inventory found one remaining divergent legacy P2 branch (`release/v0.28.0-p2-opsis-ui`). Its relevant source changes were reconciled into the current candidate before recording its history as a merge parent: progressive settings disclosure, split-bar reorder, visual presets, article evidence and opt-in bounded activity history with filtering and JSON export. Existing ABI 1.0.0.0, current dependencies and modern host theme behavior are retained rather than reverting to legacy package versions. The existing three-argument timeline API is preserved.

This is source reconciliation, not production certification. Main and releases remain unchanged. Candidate Windows build, tests, ABI, installer, soak and security checks require successful results; the preceding security workflow reported failure without job details. No branch deletion.
