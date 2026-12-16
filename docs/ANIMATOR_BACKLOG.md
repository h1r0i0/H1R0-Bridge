# H1R0 Bridge — Animator backlog / Aura Nexus
Status: OPEN, assigned to role 14 (Motion Designer). Baseline: development eb4a7b189edfb5406fc09cec98c61d905fd4a80c. No motion implementation or acceptance is claimed here.
Dependency: UI/UX owns layout/components; Animator owns motion resources and animation state machine. Coordinate shared files before modifying them; keep separate task branch and PR. DQC's independent correction list in docs/DQC_MOTION_REVIEW.md is mandatory once integrated.

## Baseline
WPF MainWindow.xaml: static radial-gradient core and rings, standard Button/ComboBox/CheckBox/TextBox, one ScrollViewer. Remote style.css: static orb, nav, cards, native progress; app.js changes connection/status/theme directly. Real WPF and browser screenshots: GitHub Actions run 49901815904. No existing motion trace was reviewed, so smoothness is unverified.
References: https://developer.apple.com/design/human-interface-guidelines/motion ; https://learn.microsoft.com/en-us/windows/apps/design/motion/ ; https://developer.apple.com/help/app-store-connect/manage-app-accessibility/reduced-motion-evaluation-criteria . Use principles, preserve Aura Nexus identity.
Proposed timing tokens (starting targets, subject to measured DQC review): instant safety state; 120 ms micro, 180 ms control, 240 ms content, 320 ms major transition only if justified; gentle ease-out on enter, ease-in on exit; avoid overshoot in controls. No endless decorative loops by default. System reduced motion wins. User settings Full/Reduced/Off, with effective Off when requested, and static state alternatives. Never delay actual operations or security state.

## Ordered tasks
| ID | Priority | Scope / implementation | Acceptance |
|---|---|---|---|
| AN-01 | P0 | Shared versioned motion tokens, cancellable state transitions, WPF resources and CSS variables; honor Windows accessibility and prefers-reduced-motion | duration/easing documented; Off has no decorative motion; every state has static alternative |
| AN-02 | P0 | Nexus core: disconnected, connecting, read-only connected, failure, revoked; future agent/listening/working only after real signals exist | no false connection; disconnected static; bounded event-driven glow/ring motion, no expensive per-frame blur |
| AN-03 | P0 | Buttons, toggles, segmented tabs, checkboxes, select, focus, disabled/hover/pressed on both platforms | 120–180 ms feedback, no layout shift, focus visible, keyboard/touch works, rapid input cancels prior transition |
| AN-04 | P0 | Emergency stop, revoke, timeout, gaming mode | permissions/status change immediately; no animation delay, no success-colored stale core, decorative effects stop |
| AN-05 | P1 | Dark/light/schedule/system theme transition | 180–240 ms bounded palette transition, no white flash, text contrast throughout, focus and scroll preserved |
| AN-06 | P1 | Windows future sidebar and remote tabs, page transitions | 180–240 ms opacity and small offset, no duplicate page, keyboard/back focus retained; Windows depends on UI/UX navigation |
| AN-07 | P1 | Dialogs, tooltips, menus, dropdowns, overlays, toast/status banners | consistent entry/exit, no invisible interactive surface, Escape/cancel immediate; native OS dialogs retain OS motion |
| AN-08 | P1 | Connection/checking/error/expiry and session progress | time derived from actual monotonic deadline; no deceptive progress; no countdown drift; no token exposure |
| AN-09 | P1 | Local diagnostics, file metadata, screen-save and ADB result states | pending and completed states tied to actual outcomes, status text legible, no fake success; cancellation wins |
| AN-10 | P1 | Bind recording, key chips, conflict, cancel and reset | no delayed recording/stop; simultaneous keys displayed correctly, no layout jitter or raw key logging |
| AN-11 | P2 | History append/clear, expandable settings and lists | preserve scroll anchor; no distracting reanimation of unchanged rows; screen-reader announcements not repeated |
| AN-12 | P2 | Splash/startup, window minimize/restore, tray and notifications when implemented | startup never waits for decoration; respect native animation; no background animation |
| AN-13 | P2 | Future screen/control, voice, task/mentor overlays | show only real states, no fake listening/AI action; no motion obscuring controls or screen content; blocked until corresponding feature exists |
| AN-14 | P0 | Performance and lifecycle: stop clocks when hidden/minimized/off/game mode; avoid layout/blur rerenders; dispose animations | no leaked clocks/handlers after repeated transitions; compare idle/active CPU GPU RAM frame times and game baseline per PERFORMANCE.md |
| AN-15 | P0 | Full motion inventory and evidence harness (WPF and real-loopback browser) | each applicable effect and state covered, original video/traces and before/after frames with build SHA, viewport DPI/theme/settings; DQC re-review; phone-readable PDF |

## Verification
Test every applicable animation at 100/125/150/200% Windows DPI, 60/75/200 Hz physical displays where available, mobile viewport 320/390/430 CSS px and actual iPhone Safari when available, light/dark and auto/system changes, reduced/off, keyboard/touch/mouse, long strings and localization. Exercise interruption, reversal, 20 rapid activations, resize/theme change mid-transition, background/foreground, expiration and stop. Record p95/p99 frame-time, missed frames, input latency, CPU/GPU/memory; use approved whole-app budgets, which are still pending. No claim of physical-device acceptance from CI. DQC and QA review all evidence; unresolved tasks block release.
