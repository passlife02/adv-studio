# Security Policy

## Supported versions

Security fixes are applied to the latest released version. Older builds may not receive updates.

## Reporting a vulnerability

Please do not open a public issue for a vulnerability or a leaked credential.

Use GitHub's private vulnerability reporting on this repository when available, or contact the maintainer through the GitHub profile linked in the repository.

Include:

- affected version/commit
- reproduction steps
- impact
- any suggested mitigation

Please allow reasonable time for a fix before public disclosure.

## Sensitive data

ADV Studio stores AI endpoint settings locally on the user's machine. The repository must never contain:

- API keys or bearer tokens
- private keys
- personal save data
- third-party SDKs whose licenses do not permit redistribution
- user-uploaded assets without permission

`third_party/`, local `saves/`, build outputs and installer binaries are ignored by `.gitignore`.
