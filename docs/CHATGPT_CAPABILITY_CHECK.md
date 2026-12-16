# Official ChatGPT integration capability gate
Verified documentation: 2026-12-17. Account/device acceptance: BLOCKED, no live desktop client/account test yet.

## Supported paths and constraints
- OpenAI Help Center, Plugins in ChatGPT: https://help.openai.com/en/articles/20001256-plugins-in-chatgpt — documents desktop plugins with local MCP apps; local tools do not automatically become available on web/mobile. Plugin Creator is the documented local creation route. The account's available UI and permissions must be checked.
- OpenAI Developers, Submit desktop-only plugins: https://developers.openai.com/plugins/deploy/desktop-only — documents root mcp.json stdio configuration and PLUGIN_ROOT; public local MCP submission requires approved partner eligibility. Private local creation is a separate question, not proof of publication eligibility.
- OpenAI Help Center, Connecting custom MCP servers in ChatGPT: https://help.openai.com/en/articles/12584461-connecting-custom-mcp-servers-in-chatgpt — full custom web MCP connection is documented for Business/Enterprise/Edu, not a guaranteed Plus entitlement. Mobile creation of custom connections is unavailable. Secure tunnels do not remove plan and permission requirements.
- ChatGPT Sites hosting: https://help.openai.com/en/articles/20001547-hosting-a-plugin-with-chatgpt-sites — a hosted app is an optional research candidate, not established secure connectivity to the private PC and not an entitlement to unlimited inference.

## Minimal live proof (owner consent, no API key or paid service)
1. On actual Windows ChatGPT Desktop, verify available Plugin Creator/local plugin options and a locally executing thread. Do not copy tokens, cookies, account credentials or attempt unofficial access.
2. Install or create the existing read-only probe via supported local plugin tooling. Confirm packaging requirements and actual launch path before any install. No keyboard, screen or shell permission for this probe.
3. In a new local ChatGPT thread, select the plugin and invoke bridge_ping and bridge_system_summary. Compare returned nonce and minimal system data to the local process. Record tool name, sanitized screenshot, version, date, and pass/fail; never publish credentials.
4. Stop/uninstall the probe; confirm tool invocation cannot return stale results. Document actual account limitations.
5. Only after proof, adapt typed IPC operations under explicit local approvals, per-operation permission leases and emergency stop. Separate mobile client remains manual unless an official supported AI route is verified. Public distribution is a separate gate.
6. If local creation is unavailable, record the exact UI limitation and continue independent development; do not silently switch to a paid API or declare ChatGPT integration complete.

No live claim. No automatic account setting change. No bypass or public exposure. The existing read-only stdio probe and typed local IPC work are preparatory only.
