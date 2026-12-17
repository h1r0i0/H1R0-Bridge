# External audit 006 — intake for revision 007 (2026-12-17)
Owner supplied Claude's independent report. Decision NOT ACCEPTED. Source eafc43ca52bb5c11ed37273af6250ce8bfc3b401, visual run 49990331189, export 6d67884414294fb33bc347febdd5765d6afaf454. Auditor reports matching manifest/PDF hashes, 81 pages, 91 source files, 86 evidence files; contact sheets reviewed, not a page-by-page PDF review. No physical Windows/iOS/Android, native DWM, full motion or performance acceptance. Do not equate auditor claims with local verification.
## Findings and ownership
| ID | Priority | Finding | Work / current disposition |
|---|---|---|---|
| D-01 | P0 | mobile 320px 200% split words in tabs/actions | PR #56, regression checks on actual text rects; pending CI and visual re-review |
| D-02 | P1 | 360px Settings label splits | PR #56, test 320/360/390/430 both themes; physical fonts unverified |
| D-03 | P1 | 500px WPF checkbox clips | PR #57, wrapping and light narrow frames; pending |
| D-04 | P1 | suspected missing right content margin | NEEDS_NATIVE_CAPTURE; compare actual layout and client capture, do not assume crop is UI bug |
| D-05 | P1 | navigation 11px and clipping | PR #57 uniform 13 DIP and wrapping; pending |
| D-06 | P2 | emergency label wraps | PR #57 wider sidebar and single-line label; verify fits |
| D-07 | P2 | empty binding grid slot | PR #57 separates recording and service controls |
| D-08 | P2 | recording stop resembles action | PR #57 distinct secondary record button and explicit verb |
| D-09 | P2 | revoke dominance / proposed confirmation | PR #56 outline only; coordinator rejects delaying an emergency revoke, no behavior change. Owner can review visual decision; preserve immediate revocation. |
| D-10 | P2 | repeated session state | OPEN, mobile UI; preserve meaningful status/live announcement |
| D-11 | P2 | Reduced equals Off | OPEN, Animator; reduced short opacity/color only, Off zero; honor system reduced motion and gaming |
## Additional work
DZ-11 unify stopped/off terminology without changing semantics; DZ-12 keyboard focus screenshots; DZ-13 tooltip in both themes. AZ-01/02 capture real sequences and physical DWM/device traces, AZ-03 reduced/off distinction, AZ-04 feedback cancellation, AZ-05 page transitions, AZ-06 finite orb, AZ-07 expiry/background, AZ-08 atomic theme unless intermediate contrast verified, AZ-09 truthful busy visual, AZ-10 texture zoom. External proposed p95/p99 16.7ms is not an approved physical budget or proven performance.
Old open/untested: DQ-116, DQM-05/06/08/09, AN-A6/A9; all earlier PARTIAL entries retain their evidence gaps. Missing system dialogs/toasts/tray/splash/installer/loading/offline; inventory and requirements must be reconciled, no unapproved confirmation for emergency revoke.
## Integration
Review exact head of #56 and #57, successful validation + visual evidence required, examine fresh frames and re-run after integration. Do not claim fixes accepted from code alone. No main merge, no release, both final series remain 0/10. No new automation. Next export only after combined changes and DQC review; use fresh SHA and public manifest. Continue functional critical path independently when possible.
