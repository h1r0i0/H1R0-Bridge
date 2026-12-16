# Git collaboration
- `main`: no stable release until Release Gate passes.
- `development`: integrated, experimental snapshots and reviewed changes.
- `agent/architect`, `agent/core`, `agent/ai-integration`, `agent/ui-ux`, `agent/connectivity`, `agent/security`, `agent/optimization`, `agent/qa`, `agent/release`, `agent/agent-factory`, `agent/supervisor`, `agent/completion-controller`: isolated role branches. A branch alone does not mean work is running.
- Use separate worktrees and disjoint file ownership for independent work. Review PRs against development. No force pushes. Record tested SHA and conflicts.
- Initial snapshot tags `prototype-0.0.1`–`prototype-0.0.5` are history imports, not verified releases.
- Initial local repository uses main as an empty-release marker. Do not publish a release from it.
- Windows CI compiles and publishes experimental artifacts, not physical-device acceptance. Do not enable paid Actions minutes without owner approval.
- Both bug and optimization acceptance require 10 consecutive complete cycles on the final identical artifact. Any changed artifact invalidates both.
