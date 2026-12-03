# Contributing to LeanETRM

Contributions are welcome, including small bug fixes and documentation updates.
The Project and ordinary contributions are licensed under the
[Apache License, Version 2.0](LICENSE).

## Sign off your contributions

Every contributor must certify the [Developer Certificate of Origin, version 1.1](https://developercertificate.org/)
(DCO) by adding a `Signed-off-by` line to each contribution commit. Git can add it
using your configured name and email:

```sh
git commit -s
```

The sign-off certifies that you have the right to submit the work under its
stated open source license. Read the DCO before signing. It is a certification,
not a cryptographic commit signature. Your sign-off name and email become part
of the public commit history.

For an existing commit that you authored and are entitled to sign off:

```sh
git commit --amend --no-edit -s
```

If a pull request contains several commits, each needs the appropriate sign-offs.
Coordinate with any collaborators before rewriting a shared branch; do not add
another person's certification on their behalf.

Casual contributors do not need to sign a separate CLA. Reporting a bug, asking
a question or joining a discussion does not require a DCO sign-off.

## Documentation is part of every PR

Review documentation impact for every change. Update the relevant Markdown files
in the same PR; documentation is part of completion, not a follow-up task.

- Update [README.md](README.md) for changed capabilities or user-visible scope.
- Update the owning feature contracts and user/operations guides in `docs/`,
  including examples, navigation, supported behavior and limitations.
- Update [the plan](docs/plan.md) when work completes or remaining scope changes,
  and [decisions](docs/decisions.md) when a decision changes. Record only checks
  actually performed in the relevant verification record.
- Check related documents for stale or contradictory claims. Keep dated
  verification as historical evidence; distinguish branch implementation,
  merged capability, deployed releases and proposed work. Reconcile pending-PR
  descriptions when their work is integrated.

List the updated documents and material limitations in the PR description. If the
change has no documentation impact, explain why; an unrelated Markdown edit is
not a substitute. Reviewers verify this with the code before merge. The
[PR template](.github/pull_request_template.md) includes the required review.

## Core contributors

The Maintainer designates core contributors in writing before granting commit
access or assigning ongoing responsibility for a module. Before beginning that
role, an individual must also sign the
[Core Contributor Agreement, version 1.2](CLA.md). It preserves contributor
copyright and grants additional rights, including commercial and proprietary
relicensing. DCO sign-offs remain required for core contributors.

Request the signing process directly from the Maintainer. Keep signed agreements
and employer permissions out of public issues, pull requests and repository files.

## Rights and third-party material

All contributors, including people submitting small fixes, must have permission
to contribute their work. If an employer or client owns relevant rights, resolve
that authorization before submitting. Do not submit confidential information or
trade secrets. A sign-off or individual agreement cannot grant rights you do not
hold.

Submit third-party material separately, identify its source, author and license,
and preserve applicable notices. The Maintainer reviews it under its existing
license; signing the core agreement does not change those terms.

## Development

LeanETRM is built to be maintained primarily by AI, with human customization and
cleanup welcome. Keep contracts explicit and pair changes with thorough behavior
tests using independently derived expectations—the specification and verification
suite are what make future refactoring and model-driven rewrites safe.

Read the [project instructions](AGENTS.md), [architecture](docs/architecture.md)
and [delivery plan](docs/plan.md). Start new behavior and bug fixes with a
meaningful failing behavior check, and run the relevant
[verification checks](docs/verification.md).

For a small, concrete operating contribution, start with the
[Scheduling workflow roadmap](docs/scheduling-roadmap.md). It distinguishes
working features from TBD areas, including crude parcels, pipeline movements
and shipping. Bring a synthetic example and scope one workflow at a time.

Maintainers can follow the [DCO and agreement setup instructions](docs/contributing-setup.md)
to configure signing checks and retain core agreement records.
