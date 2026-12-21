# Security and privacy reports

Please report vulnerabilities privately to the MJCSStudios maintainers through [GitHub private vulnerability reporting](https://github.com/MJCSStudios/Delvionics/security/advisories/new). The repository owner must enable private vulnerability reporting in GitHub before this channel becomes available. If it is unavailable, open an issue asking for a private reporting channel without disclosing the vulnerability or personal data.

You can also open the repository's **Security** tab, select **Advisories**, and click **Report a vulnerability**. Do not open public issues or pull requests containing vulnerability details. Keep those details private while maintainers investigate and coordinate a fix.

Include the affected version, a description of the vulnerability, steps to reproduce it, and its potential impact. Remove sensitive information from logs and screenshots before submitting them.

Use [GitHub Issues](https://github.com/MJCSStudios/Delvionics/issues) for ordinary support and feature requests. For a sensitive privacy request, use the private reporting channel. Never attach game passphrases, pairing codes, private links, cookies, identity files, device registries or unredacted logs.

The latest stable release is the supported version. Keep the dashboard on your trusted local network. Update checks are optional and off by default. A manual check, or an enabled daily automatic check, contacts GitHub for public release metadata and exposes the requesting PC's public IP address and application version to GitHub. No game telemetry, pairing information or credentials are sent. GitHub applies its own privacy policy. The local update preference and last attempted check are stored in `updates.json` under the app's per-user settings folder.

Update notifications link to this project's releases. They do not download, replace or run an executable. Release checks use normal HTTPS certificate validation and do not require a personal access token.
