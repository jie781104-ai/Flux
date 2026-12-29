# Local checks

On a Windows x64 machine with WebView2 installed, use a new Windows PowerShell window in the project root. Keep the desktop active. No game session is needed.

## Connectivity

Run .\tests\conn.ps1 to check diagnostic outcomes, changes of route, the repair decision and release version ordering. It also runs a live network check. No DHCP renewal or cache flush is performed by this test.

## Panel timing

Run these two commands in the same window.

    $env:FLUX_SMOOTH='1'
    .\tests\film.ps1 -WarmSeconds 6 -MeasureOnly

Wait for "done motion" in the printed output directory's timeline.log. This uses a separate read-only app process. The test clicks the palette twice and opens Focus, Settings and More once per window mode. It then closes its own window. Repeat before drawing conclusions about rare stalls.

Each metric is based on requestAnimationFrame callback intervals in the first 580 ms following a click. The log reports the sample count, P95, maximum interval and count over 25 ms. Timing is in milliseconds. Results depend on display, scaling, system load and WebView2. These are UI timing measurements, not compositor presentation statistics or game FPS. Do not distribute test captures or logs without reviewing them.
