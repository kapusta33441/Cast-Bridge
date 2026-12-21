# Security

Report suspected vulnerabilities privately through GitHub's **Security → Report a vulnerability** if enabled, or request a private contact from the maintainer without including sensitive details. Include the version, impact, expected behavior and a minimal reproduction. Remove IP addresses, device names, identifiers, paths and tokens from logs.

The receiver is designed for trusted networks and accepts sessions without a PIN. UxPlay handles network input. The launcher runs as the current user and reads firewall policy for diagnostic hints. It does not modify firewall rules. Keep the application and its bundled runtime in a trusted folder. Review dependency updates before deploying.

The portable app and installer use the same per-user preferences. Enabling launch at sign-in writes the CastBridge value under the current user's Windows Run key. Logs stay in memory unless copied or exported. Unsigned builds should be verified against a trusted checksum.
