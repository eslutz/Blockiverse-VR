# ADR 001: Release versioning

## Decision

Use `ProjectSettings/BlockiverseVersion.txt` as the reviewable SemVer base.
Keep it out of the repository root because a root `VERSION` can shadow the
C++ `<version>` header on case-insensitive IL2CPP build hosts.

| Build | Android version name |
| --- | --- |
| Local development | Preserve the committed project value |
| CI smoke | `MAJOR.MINOR.PATCH-ci.runRUN.ATTEMPT.SHORTSHA` |
| Alpha | `MAJOR.MINOR.PATCH-alpha.runRUN.ATTEMPT.SHORTSHA` |
| Beta candidate | `MAJOR.MINOR.PATCH-beta.N` |
| RC candidate | `MAJOR.MINOR.PATCH-rc.N` |
| Production | `MAJOR.MINOR.PATCH` |

For example, `0.1.0-alpha.run318.4.663f074` is an Alpha version name.

Keep local development names stable so separately built copies of the same
revision can join each other. Use seconds since 2020-01-01 UTC (Unix epoch
seconds `1577836800`) for Android version codes, including local APKs by
default. Keep upload codes increasing across channels.

Validate pull requests without Meta credentials. Upload signed Alpha builds
from trusted refs. Set the intended release-facing name before Alpha upload
when preparing a promotion candidate. Promote the exact tested artifact
through Beta, RC, and Store, preserving its package, signature and metadata.

See [build and release](../../engineering/build-and-release.md) for workflow
details and [Addendum C](../addenda/C-release-compatibility.md) for cross-play
and coordinated releases.
