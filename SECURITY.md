# Security Policy

The MimeKit team takes the security of our software products and services seriously.

If you believe you have found a security vulnerability in the MimeKit repository, please report it to us as described below.

## Supported Versions

Only the latest MimeKit 5.x release receives security fixes. Fixes are not
backported to 4.x or earlier releases.

| Version | Supported          |
| ------- | ------------------ |
| 5.x     | :white_check_mark: |
| < 5.0   | :x:                |

## Reporting a Vulnerability

**Please do not report security vulnerabilities through public GitHub issues.**

Instead, please report them via a [Private Security Advisory](https://github.com/jstedfast/MimeKit/security/advisories/new) submission.

For more information about the fields available and guidance on filling in the form, see
"[Creating a repository security advisory](https://docs.github.com/en/code-security/security-advisories/working-with-repository-security-advisories/creating-a-repository-security-advisory)"
and "[Best practices for writing repository security advisories.](https://docs.github.com/en/code-security/security-advisories/guidance-on-reporting-and-writing-information-about-vulnerabilities/best-practices-for-writing-repository-security-advisories)"

### Response Times

The growing volume of AI-assisted reports has increased the time we spend
reviewing submissions. We prioritize reports based on potential impact and
cannot guarantee a response within a specific timeframe.

If you haven't received an acknowledgment after a week, please follow up
by [email](mailto:jestedfa@microsoft.com?subject=MimeKit%20Security%20Advisory)
with a link to your private report rather than submitting it again.

### What to Include

Please submit one report per root cause. If several inputs trigger the same
problem, include them in a single report. Tell us:

* **Where you reproduced it.** Include the MimeKit package and version, .NET
  runtime, operating system, and any non-default settings. Please check the
  latest supported release.
* **What the attacker controls.** For example, can a sender trigger the
  problem just by sending a message, or must the application first extract
  an attachment, convert HTML, or verify a signature?
* **How to reproduce it.** Include a minimal message or other sample input,
  the code that processes it, and the expected and observed results. Use
  synthetic data and omit private keys and personal information.
* **What the security impact is.** Explain how the behavior affects an
  application using MimeKit. For a resource exhaustion report, include input
  sizes and measured time or memory use at several sizes, if safe to do so.

An exception on malformed input or a difference between parsers isn't by
itself evidence of a vulnerability. Explain what goes wrong for the caller.
If you're unsure whether the impact is security-sensitive, report it privately.

### Automated and AI-Assisted Reports

We welcome findings from fuzzers, scanners, and AI tools. Please verify
the findings yourself before submitting them. We may close bulk reports
or unverified tool output without investigating each claim. If reproducing
the issue would be unsafe, explain why and include the evidence you have.

## Verifying Releases

Starting with MimeKit 5.0, every release built by the [Release workflow](.github/workflows/release.yml)
has a signed [build provenance attestation](https://docs.github.com/en/actions/security-guides/using-artifact-attestations-to-establish-provenance-for-builds)
for its NuGet packages and for the assemblies within them. You can use the
[GitHub CLI](https://cli.github.com/) to verify that an assembly was built from this repository:

```
gh attestation verify ~/.nuget/packages/mimekit.core/<version>/lib/net8.0/MimeKit.Core.dll --repo jstedfast/MimeKit
```

Note: Verify the assemblies rather than the `.nupkg` files that you download from nuget.org. NuGet.org adds its own
repository signature to every package, so a downloaded `.nupkg` will not match the attested one.

## Preferred Languages

All communications should be in English.
