# Security

## Reporting a vulnerability

Please don't report security problems in a public issue. Report them privately through GitHub
instead: open the repository's **Security** tab and choose **Report a vulnerability**. Only the
maintainer sees the report.

It helps to include:

- what an attacker could do, and what they'd need first (for example, files on the PC or a
  network position);
- how to reproduce it, with the Yap-o-Matic version (in the Settings window's title bar);
- anything you've found about the cause.

Yap-o-Matic is maintained by one person in their own time. You can expect a first reply within a
week. A fix ships in a new release, and the report is credited to you in its notes unless you'd
rather it wasn't.

## Supported versions

Only the latest release gets security fixes. Updating is running the newer installer; your
settings and downloads stay.

## What's in scope

- The Yap-o-Matic app and its installer.
- The addon it installs into World of Warcraft.
- How the app downloads its speech models and NVIDIA's CUDA files on first use: where from, and
  how a download is checked before it's used.

Problems in World of Warcraft itself, in the speech models, or in the libraries listed in
`THIRD-PARTY-NOTICES.md` belong with their own makers. If one of them affects Yap-o-Matic, a report
here is still welcome.
