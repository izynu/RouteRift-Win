#!/usr/bin/env python3
"""Generate the RouteFit website pages from a single shell so navigation,
footer, and metadata stay consistent and every link resolves.
Run: python3 website/_generate.py
"""
from pathlib import Path

HERE = Path(__file__).parent

NAV = [
    ("index.html", "Home"),
    ("features.html", "Features"),
    ("screenshots.html", "Screenshots"),
    ("download.html", "Download"),
    ("documentation.html", "Docs"),
    ("installation.html", "Install"),
    ("commands.html", "Commands"),
    ("architecture.html", "Architecture"),
    ("security.html", "Security"),
    ("faq.html", "FAQ"),
]

LOGO = """<svg viewBox="0 0 64 64" aria-hidden="true"><path d="M32 5 L55 15 L55 40 Q55 55 32 61 Q9 55 9 40 L9 15 Z" fill="none" stroke="#c6a15b" stroke-width="3" opacity="0.55"/><path d="M8 32 L22 32 L31 18 L42 44 L56 32" fill="none" stroke="#c4707f" stroke-width="5" stroke-linecap="round" stroke-linejoin="round"/></svg>"""


def nav(active):
    out = []
    for href, label in NAV:
        cur = ' aria-current="page"' if href == active else ""
        out.append(f'        <a href="{href}"{cur}>{label}</a>')
    out.append('        <a href="https://github.com/izynu/RouteRift-Win">GitHub</a>')
    return "\n".join(out)


def footer():
    return (
        '    <footer class="site-footer">\n'
        '      <div class="wrap footer-grid">\n'
        '        <div>\n'
        f'          <a class="brand" href="index.html">{LOGO} RouteFit</a>\n'
        '          <p style="margin-top:0.7rem;max-width:34ch">A system-wide VPN client for Windows, built on WireGuard. You bring the server.</p>\n'
        '        </div>\n'
        '        <div><h4>Product</h4><a href="features.html">Features</a><a href="download.html">Download</a><a href="installation.html">Installation</a></div>\n'
        '        <div><h4>Docs</h4><a href="commands.html">Commands</a><a href="architecture.html">Architecture</a><a href="security.html">Security</a></div>\n'
        '        <div><h4>Project</h4><a href="https://github.com/izynu/RouteRift-Win">GitHub</a><a href="changelog.html">Changelog</a><a href="about.html">About</a><a href="privacy.html">Privacy</a><a href="terms.html">Terms</a></div>\n'
        '      </div>\n'
        '    </footer>'
    )


def shell(active, title, desc, body, doc_nav=None):
    if doc_nav:
        items = "\n".join(f'          <a href="#{a}">{l}</a>' for a, l in doc_nav)
        docnav = f'        <aside class="doc-nav" aria-label="On this page">\n{items}\n        </aside>\n'
        main = f'      <div class="wrap doc-body">\n{docnav}        <div class="doc-content">\n{body}\n        </div>\n      </div>'
    else:
        main = f'      <div class="wrap doc-content" style="max-width:820px;padding:2rem 0 3.5rem">\n{body}\n      </div>'
    return f"""<!doctype html>
<html lang="en">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>{title} · RouteFit</title>
  <meta name="description" content="{desc}">
  <link rel="canonical" href="https://izynu.github.io/RouteRift-Win/{active}">
  <link rel="icon" href="assets/logo.svg" type="image/svg+xml">
  <link rel="stylesheet" href="css/main.css">
</head>
<body>
  <header class="site-header">
    <div class="wrap nav">
      <a class="brand" href="index.html">{LOGO} RouteFit</a>
      <button class="nav-toggle" aria-expanded="false" aria-label="Toggle navigation">&#9776;</button>
      <nav class="nav-links" aria-label="Primary">
{nav(active)}
      </nav>
    </div>
  </header>
  <main>
    <section class="doc-hero">
      <div class="wrap">
        <span class="eyebrow">RouteFit</span>
        <h1>{title}</h1>
        <p>{desc}</p>
      </div>
    </section>
    {main}
  </main>
{footer()}
  <script src="js/main.js"></script>
  <script src="js/copy.js"></script>
</body>
</html>
"""


PAGES = {}

PAGES["features.html"] = ("Features", "Every feature, and an honest status for each.", """
<h2 id="core">Core VPN</h2>
<div class="grid grid-2">
  <div class="card"><h3>WireGuard tunnel</h3><p>All device traffic is routed through a WireGuard server using the official WireGuard for Windows tooling and Wintun adapter.</p><span class="tag done">Implemented</span></div>
  <div class="card"><h3>System-wide routing</h3><p>Default routes are installed for the tunnel; the server address keeps its physical route so the handshake can leave the machine.</p><span class="tag done">Implemented</span></div>
  <div class="card"><h3>IPv4 and IPv6 control</h3><p>IPv4 is routed. IPv6 is blocked by default because fail-closed is safer than a partial tunnel.</p><span class="tag done">Implemented</span></div>
  <div class="card"><h3>Honest verification</h3><p>A session reports Connected only after the tunnel is up and an independent exit IP check shows a change.</p><span class="tag done">Implemented</span></div>
</div>
<h2 id="security">Protection</h2>
<div class="grid grid-2">
  <div class="card"><h3>Kill switch</h3><p>Fail-closed via the Windows Filtering Platform. If the tunnel drops, traffic stays blocked.</p><span class="tag done">Implemented</span></div>
  <div class="card"><h3>DNS protection</h3><p>The resolver is captured before change and restored on disconnect.</p><span class="tag done">Implemented</span></div>
  <div class="card"><h3>Always-on</h3><p>Keep the kill switch engaged until you explicitly disconnect.</p><span class="tag done">Implemented</span></div>
  <div class="card"><h3>Split tunneling</h3><p>Route by destination prefix today; per-application routing is planned.</p><span class="tag plan">Partial</span></div>
</div>
<h2 id="tooling">Tooling</h2>
<div class="grid grid-2">
  <div class="card"><h3>Command line</h3><p><code>routefit</code> with JSON output and exit codes 0/1/2/3.</p><span class="tag done">Implemented</span></div>
  <div class="card"><h3>Diagnostics</h3><p>PASS/WARN/FAIL/SKIP checks with no fabricated passes.</p><span class="tag done">Implemented</span></div>
  <div class="card"><h3>In-app update</h3><p>Checks GitHub releases and installs only a checksum-verified installer.</p><span class="tag done">Implemented</span></div>
  <div class="card"><h3>In-app uninstall</h3><p>Removes the service, firewall rules, tunnels, data and shortcuts, and nothing else.</p><span class="tag done">Implemented</span></div>
</div>
<h2 id="planned">Planned</h2>
<div class="grid grid-2">
  <div class="card"><h3>OpenVPN</h3><p>An additional protocol.</p><span class="tag plan">Planned</span></div>
  <div class="card"><h3>Multi-hop</h3><p>Chained routing through two servers.</p><span class="tag plan">Planned</span></div>
  <div class="card"><h3>Tor over VPN</h3><p>Route Tor through the tunnel.</p><span class="tag plan">Planned</span></div>
  <div class="card"><h3>Per-app split tunnel</h3><p>Choose applications rather than prefixes.</p><span class="tag plan">Planned</span></div>
</div>
""")

PAGES["screenshots.html"] = ("Screenshots", "Genuine captures of the running RouteFit application.", """
<p>Every image below is a real capture of the actual WPF application rendered on Windows 11, not a mockup.</p>
<figure class="shot-wide"><img src="assets/screenshots/dashboard.png" alt="RouteFit dashboard" loading="lazy"><figcaption>Dashboard: connection state, exit IP, kill switch, live timer.</figcaption></figure>
<div class="grid grid-2" style="margin-top:1rem">
<figure class="shot"><img src="assets/screenshots/locations.png" alt="Locations and WireGuard import" loading="lazy"><figcaption>Locations: import a WireGuard configuration.</figcaption></figure>
<figure class="shot"><img src="assets/screenshots/security.png" alt="Security and kill switch" loading="lazy"><figcaption>Security: fail-closed kill switch.</figcaption></figure>
<figure class="shot"><img src="assets/screenshots/diagnostics.png" alt="Diagnostics" loading="lazy"><figcaption>Diagnostics: PASS/WARN/FAIL/SKIP.</figcaption></figure>
<figure class="shot"><img src="assets/screenshots/settings.png" alt="Settings and updates" loading="lazy"><figcaption>Settings: updates and uninstall.</figcaption></figure>
</div>
""")

PAGES["download.html"] = ("Download", "Get RouteFit for Windows 10 and 11.", """
<div class="card">
  <h3>Latest release</h3>
  <p>Download the installer from the GitHub releases page. Verify the SHA-256 in <code>SHA256SUMS.txt</code> before running it.</p>
  <p><a class="btn btn-primary" href="https://github.com/izynu/RouteRift-Win/releases/latest">Open releases</a></p>
</div>
<div class="note warn"><strong>Signing status:</strong> builds are currently unsigned, so Windows SmartScreen will warn on first run. Signed builds require a code-signing certificate. This is stated openly rather than hidden.</div>
<h2 id="files">Files</h2>
<div class="table-wrap"><table><thead><tr><th>File</th><th>Purpose</th></tr></thead><tbody>
<tr><td><code>RouteFit-Setup-x64.exe</code></td><td>Installer: app, service, CLI, shortcuts, uninstaller.</td></tr>
<tr><td><code>RouteFit-Portable-x64.zip</code></td><td>Portable application folder (service still requires install).</td></tr>
<tr><td><code>SHA256SUMS.txt</code></td><td>Checksums for the two files above.</td></tr>
</tbody></table></div>
""")

PAGES["installation.html"] = ("Installation", "Install RouteFit on Windows 10 or Windows 11.", """
<h2 id="req">Requirements</h2>
<ul>
  <li>Windows 10 (1809 or later) or Windows 11, x64.</li>
  <li>WireGuard for Windows installed, which provides <code>wireguard.exe</code> and <code>wintun.dll</code>.</li>
  <li>A WireGuard server configuration from your provider or your own server.</li>
  <li>Administrator rights to install the service.</li>
</ul>
<h2 id="install">Install</h2>
<ol>
  <li>Download <code>RouteFit-Setup-x64.exe</code> from the releases page.</li>
  <li>Verify its SHA-256 against <code>SHA256SUMS.txt</code>.</li>
  <li>Run the installer as administrator.</li>
  <li>The installer registers and starts <code>RouteFitService</code> and creates shortcuts.</li>
</ol>
<h2 id="verify">Verify</h2>
<pre><code>routefit version
routefit status</code></pre>
<p>A working install prints the version and reports the service state.</p>
<h2 id="uninstall">Uninstall</h2>
<p>Use the in-app Uninstall button, or Settings, Apps, RouteFit. The uninstaller removes the service, RouteFit's firewall provider and sublayer, its WireGuard tunnel, its files and shortcuts.</p>
""")

PAGES["setup.html"] = ("Setup Guide", "Configure an endpoint and connect.", """
<h2 id="endpoint">Add an endpoint</h2>
<p>RouteFit is a client. It does not ship servers. Open Locations and import a WireGuard configuration file (<code>.conf</code>) from your provider or your own server. The private key is stored with Windows DPAPI and never logged.</p>
<h2 id="connect">Connect</h2>
<p>Select the endpoint and press Connect. RouteFit engages the kill switch first, brings the tunnel up, installs routes, applies DNS, then verifies the exit IP.</p>
<h2 id="verify">Verify the tunnel</h2>
<pre><code>routefit status
routefit diagnostics</code></pre>
<p>Diagnostics reports the tunnel interface, routing, kill switch, DNS, IPv6 and exit IP. A tunnel is only confirmed when the exit IP differs from your real address.</p>
""")

PAGES["commands.html"] = ("Commands", "The routefit command-line interface.", """
<h2 id="commands">Commands</h2>
<div class="table-wrap"><table><thead><tr><th>Command</th><th>Description</th></tr></thead><tbody>
<tr><td><code>routefit status [--json]</code></td><td>Connection state and exit IP.</td></tr>
<tr><td><code>routefit connect [--json]</code></td><td>Connect the selected endpoint.</td></tr>
<tr><td><code>routefit disconnect [--json]</code></td><td>Disconnect.</td></tr>
<tr><td><code>routefit locations [--json]</code></td><td>List configured endpoints.</td></tr>
<tr><td><code>routefit diagnostics [--json]</code></td><td>Run diagnostics.</td></tr>
<tr><td><code>routefit health [--json]</code></td><td>Alias of diagnostics.</td></tr>
<tr><td><code>routefit version</code></td><td>Print the version.</td></tr>
</tbody></table></div>
<h2 id="exit">Exit codes</h2>
<p><code>0</code> success, <code>1</code> error, <code>2</code> usage error, <code>3</code> service unreachable.</p>
<h2 id="example">Example</h2>
<pre><code>$ routefit status
State    : Connected
Exit IP  : 203.0.113.42
Kill     : engaged</code></pre>
""")

PAGES["protocols.html"] = ("Protocols", "WireGuard today, OpenVPN planned.", """
<h2 id="wireguard">WireGuard</h2>
<p>WireGuard is the only implemented protocol. It is modern, small and fast, and uses Curve25519 keys. RouteFit generates and derives keys per RFC 7748 and drives the official WireGuard for Windows tooling; it does not implement the handshake itself.</p>
<h2 id="openvpn">OpenVPN</h2>
<p>Planned. It is not advertised as available because it is not implemented.</p>
<h2 id="systemwide">System-wide</h2>
<p>RouteFit routes the whole device, not a single browser. Default routes point at the tunnel, and the kill switch blocks anything that tries to leave outside it.</p>
""")

PAGES["architecture.html"] = ("Architecture", "How RouteFit is layered.", """
<h2 id="layers">Layers</h2>
<pre><code>[ RouteFit.exe ]  WPF GUI, unprivileged
      |  named-pipe IPC (ACL restricted)
      v
[ RouteFitService.exe ]  LocalSystem
      |-- ConnectionOrchestrator
      |     (kill switch -> tunnel -> routes -> DNS -> verify)
      |-- WireGuard tunnel  (wireguard.exe + Wintun / WireGuardNT)
      |-- WFP kill switch   (RouteFit provider + sublayer)
      |-- Route manager     (netsh; snapshot + restore)
      +-- DNS manager       (netsh; snapshot + restore)</code></pre>
<h2 id="ordering">Connect ordering</h2>
<p>The kill switch is engaged before any tunnel work. If the tunnel fails, everything is rolled back in reverse and the kill switch is released only when it is safe, so the machine never falls back to plaintext mid-connection.</p>
<h2 id="privilege">Privilege split</h2>
<p>The GUI never needs administrator rights. Only the service is privileged, and it is reachable only over a pipe whose ACL grants Administrators and authenticated users.</p>
""")

PAGES["security.html"] = ("Security", "How RouteFit protects traffic and data.", """
<h2 id="killswitch">Kill switch</h2>
<p>Fail-closed via the Windows Filtering Platform. When engaged, all outbound traffic except the tunnel, loopback, the configured DNS server and permitted LAN prefixes is blocked. RouteFit owns one WFP provider and sublayer and removes only those.</p>
<h2 id="keys">Key handling</h2>
<p>WireGuard private keys are encrypted with Windows DPAPI (LocalMachine scope) and never logged or placed on a command line. The tunnel engine writes a temporary config with a hardened ACL, hands it to wireguard.exe, then deletes it.</p>
<h2 id="updates">Updates</h2>
<p>The updater refuses to install a release that does not publish a SHA256SUMS.txt covering the installer, and refuses on mismatch.</p>
<h2 id="honesty">What a VPN can and cannot do</h2>
<p>A VPN server operator can observe your exit traffic. RouteFit does not claim anonymity, no-logs, or protection from a compromised server. See the threat model in the repository.</p>
""")

PAGES["privacy.html"] = ("Privacy Policy", "What RouteFit stores and sends.", """
<h2 id="local">Stored locally</h2>
<p>Under <code>%ProgramData%\\RouteFit</code>: settings.json, profiles.json, DPAPI-encrypted keys, and local logs. No private key is stored in plaintext, and logs never contain keys.</p>
<h2 id="network">Sent over the network</h2>
<ul><li>Traffic through your configured VPN server, encrypted by WireGuard.</li><li>A request to the GitHub releases API only when you ask it to check for updates.</li></ul>
<h2 id="no-tracking">No tracking</h2>
<p>No telemetry, no analytics, no accounts, no crash reporting.</p>
<h2 id="operator">Your provider</h2>
<p>The operator of the server you connect to can see your originating IP and the traffic as it leaves that server, subject to their logging policy. RouteFit cannot change that.</p>
""")

PAGES["terms.html"] = ("Terms and Conditions", "Terms for using RouteFit.", """
<div class="note warn">This is a template. The operator legal name, jurisdiction and contact address are placeholders and must be completed before any commercial distribution.</div>
<h2 id="use">Acceptable use</h2>
<p>You may use RouteFit only on systems you are authorized to administer and in compliance with the laws that apply to you. You may not use it to attack, harass, or infringe the rights of others.</p>
<h2 id="warranty">No warranty</h2>
<p>RouteFit is provided as is, without warranty of any kind. The authors are not liable for any damages arising from its use, including data loss or network misconfiguration.</p>
<h2 id="responsibility">Your responsibility</h2>
<p>You are responsible for the VPN server you configure, for keeping it secure, and for any traffic you send through it.</p>
<h2 id="license">License</h2>
<p>RouteFit is licensed under the GNU Affero General Public License v3. See the LICENSE file in the repository.</p>
""")

PAGES["troubleshooting.html"] = ("Troubleshooting", "Common issues and fixes.", """
<h2 id="service">Service not running</h2>
<p><code>routefit status</code> returns exit code 3. Start the service:</p>
<pre><code>sc.exe query RouteFitService
sc.exe start RouteFitService</code></pre>
<h2 id="tunnel">Tunnel will not establish</h2>
<p>Check that WireGuard for Windows is installed, that the endpoint host and port are reachable, and that the keys match your server. RouteFit reports the handshake failure rather than showing Connected.</p>
<h2 id="kill">Kill switch stuck after a crash</h2>
<p>The kill switch is fail-closed, so a crash leaves traffic blocked, which is intended. Reconnect, or disable the kill switch in Security, then retry.</p>
<h2 id="dns">DNS not protected</h2>
<p>Run <code>routefit diagnostics</code>. If DNS is reported as skipped, the tunnel is down, so DNS protection is not active by design.</p>
""")

PAGES["changelog.html"] = ("Changelog", "Release history.", """
<h2 id="v100">1.0.0</h2>
<ul>
  <li>Windows service with ACL-restricted named-pipe IPC.</li>
  <li>WireGuard tunnel via official WireGuard for Windows tooling and Wintun.</li>
  <li>Fail-closed kill switch via the Windows Filtering Platform.</li>
  <li>Route and DNS managers with snapshot and restore.</li>
  <li>Verified connection state and RFC 7748-checked key handling.</li>
  <li>Diagnostics, CLI, in-app update and in-app uninstall.</li>
  <li>NSIS installer and Windows CI.</li>
</ul>
""")

PAGES["faq.html"] = ("FAQ", "Honest answers.", """
<h2 id="is-vpn">Is RouteFit a VPN service?</h2>
<p>No. It is a client. You bring your own WireGuard server or configuration. It ships no servers.</p>
<h2 id="free">Is it free?</h2>
<p>Yes, under AGPL-3.0. You still need a server, which may cost money.</p>
<h2 id="anonymous">Does it make me anonymous?</h2>
<p>No. A VPN hides your IP from sites you visit, but the VPN server operator can see your traffic. RouteFit does not claim anonymity.</p>
<h2 id="routeRfit">How is this related to RouteRift?</h2>
<p>RouteRift is an interactive Tor controller for Kali Linux. RouteFit shares some engineering principles, such as fail-closed design and honest status, but it is an independent Windows application.</p>
<h2 id="signing">Why does Windows warn when I run it?</h2>
<p>Builds are currently unsigned, so SmartScreen warns. Verify the SHA-256 checksum before running.</p>
""")

PAGES["about.html"] = ("About", "What RouteFit is and how it is built.", """
<h2 id="what">What it is</h2>
<p>RouteFit is an open-source Windows VPN client built on WireGuard, with a fail-closed kill switch, DNS protection, diagnostics, a CLI, and in-app update and uninstall.</p>
<h2 id="relationship">Relationship to RouteRift</h2>
<p><a href="https://github.com/izynu/RouteRift">RouteRift</a> is an interactive Tor network controller for Kali Linux. RouteFit takes design and engineering ideas from it, such as fail-closed routing and honest status reporting, but is independently implemented for Windows.</p>
<h2 id="license">License</h2>
<p>AGPL-3.0.</p>
""")

for name, (title, desc, body) in PAGES.items():
    (HERE / name).write_text(shell(name, title, desc, body), encoding="utf-8")
    print("wrote", name)

doc_body = """
<h2 id="start">Start here</h2>
<div class="grid grid-2">
  <div class="card"><h3><a href="installation.html">Installation</a></h3><p>Install on Windows 10 or 11.</p></div>
  <div class="card"><h3><a href="setup.html">Setup guide</a></h3><p>Import a WireGuard config and connect.</p></div>
  <div class="card"><h3><a href="commands.html">Commands</a></h3><p>The routefit CLI.</p></div>
  <div class="card"><h3><a href="architecture.html">Architecture</a></h3><p>How the pieces fit together.</p></div>
  <div class="card"><h3><a href="security.html">Security</a></h3><p>Kill switch, keys and updates.</p></div>
  <div class="card"><h3><a href="troubleshooting.html">Troubleshooting</a></h3><p>Common issues.</p></div>
</div>
"""
(HERE / "documentation.html").write_text(
    shell("documentation.html", "Documentation", "Guides for installing, configuring and operating RouteFit.", doc_body),
    encoding="utf-8")
print("wrote documentation.html")
print("done")
