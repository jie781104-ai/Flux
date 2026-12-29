# Flux private reports

The first Extreme prompt preselects sharing but does not send any data without confirmation. An explicit off value remains off. A manual report requires consent for that particular submission. The confirmation is tied to this service URL. A player choosing an event within 30 seconds submits one labeled manual summary in place of the scheduled automatic report. They cover future qualifying Extreme sessions after the game exits. Automatic reports contain no free text. Network metrics describe the selected public probe. Frame events are candidates, not identified game actions.

The D1 database stores the payload, a timestamp and one-way receipt digests. The operator opens a loopback dashboard with a random session key. Admin credentials stay on the operator's computer, protected by Windows DPAPI, and in the Worker secret store. They are not included in the desktop package, site, commits or source archives. Withdrawals require the individual random receipt stored under the submitting Windows account. The service limits submissions and withdrawals separately, hides reports older than 30 days and runs daily expiration. Reports are voluntary and self-reported. Do not interpret counts as unique players.

## Operator

Run PowerShell 7 and Node 24 on Windows. Use a dedicated Workers Free account. For a fork, empty the Receiver constant in src/Sharing.cs first. Never point a fork at another maintainer's service.

1. Install Wrangler 4 in %LOCALAPPDATA%\FluxConsole\tools. Authorize account read, user read, workers scripts write and D1 write. Select a unique workers.dev subdomain.
2. Run service/deploy.ps1 to create the D1 database and publish the Worker with its private admin secret. Operator state stays outside the checkout. If TLS is still provisioning, run service/verify.ps1 after the domain is ready. This check temporarily creates one synthetic test report and withdraws it.
3. Run service/install-console.ps1 to install the operator-only dashboard. The desktop shortcut reads the local replay folder on demand. Player feedback is fetched only when selected. Reopen the console if its session expires. Importing a local report reads it only into the current tab.
4. Rebuild the client after verifying the destination. Run node service/check.mjs for isolated in-memory tests. Avoid uploading any local replay or test output.

Keep the dashboard on the operator's Windows account. The public client can submit and withdraw its own reports. It cannot browse the database. If the device or admin key is compromised, rotate the Worker secret and replace the encrypted operator credential.
