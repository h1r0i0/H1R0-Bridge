# Public synthetic CI visual export
This marker opts in to publication of visual CI evidence from the trusted development checkout, not from pull requests. Changing it triggers a push visual run. The separate public-review job publishes only the allowlisted PDF, ZIP, source snapshot, review instruction and manifest into an immutable `exports/visual-<source SHA>` branch. No release, no physical device material, no account credentials. Historical docs/visuals captures are not current evidence. Only a source-matched manifest identifies a valid review packet.
Initial setup: 2026-12-17. This export may be superseded by a later explicitly requested review packet.

Requested revision: 006. Publish only verified synthetic CI evidence from the final development checkout; use its actual commit from the manifest, not an earlier PR. Prompt: docs/CLAUDE_VISUAL_REVIEW_006.md.
