# Security and downloads

## Official downloads

Official builds are published only on this repository's **Releases** page. Every release contains:

- `autclis-setup.exe` — the installer
- `autclis.exe` — the portable executable
- `SHA256SUMS.txt` — the SHA-256 hash of both files

Releases are built by GitHub Actions from the tagged source code ([`.github/workflows/release.yml`](.github/workflows/release.yml)).

## Verify a download

In PowerShell, in the folder where you downloaded the file:

```powershell
Get-FileHash .\autclis-setup.exe -Algorithm SHA256
Get-FileHash .\autclis.exe -Algorithm SHA256
```

The result must match the line for that file in the release's `SHA256SUMS.txt`.

## Code signing

Releases are not Authenticode-signed yet. Windows SmartScreen may show a warning for a new, unsigned executable; confirm that it comes from this repository's Releases page and that its hash matches before running it.

## What the app does on your PC

- It sends simulated mouse and keyboard input, records your input only while you are recording, and reads small screen areas only when detection is in use.
- It runs with normal user rights (no administrator), and the installer installs per user.
- It does not use the network.

## Reporting a problem

If you find a security issue, please open an issue in this repository (or contact the maintainer privately if it should not be public yet).

Never commit private keys, certificates, or passwords to the repository.
