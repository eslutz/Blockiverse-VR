# Blockiverse documentation

Use this index to find the source for a change. The [project README](../README.md) covers setup. The separate project wiki covers released player guidance.

| Topic | Start here | Maintenance rule |
| --- | --- | --- |
| Architecture | [Plan](architecture/Blockiverse_Architecture_Plan.md), [addenda A through M](architecture/), [decisions](adr/) | Addenda describe intended design. Keep decision records and their rationale. |
| Game behavior | [Rulesets](rulesets/), [implementation matrix](rulesets/voxel_implementation_alignment_matrix.md) | Check implementation status before describing a design as shipped. |
| Alpha 56 | [Current review checklist](testing/alpha56-remediation.md), [environment](testing/alpha56-environment.md), [paired headset route](testing/paired-quest-walkthrough.md) | The [original register](alpha56-walkthrough.md) provides historical finding IDs. |
| Verification | [Testing guide](testing/README.md), [performance reports](testing/performance/README.md) | Keep reusable steps here. Record build-specific results in CI or release artifacts. |
| Server operations | [Setup](server/README.md), [configuration](server/configuration.md), [security and enrollment](server/security-posture.md) | The server release workflow packages these files. |
| Player reference | [Field guide](field-guide/README.md), [settlements](living-settlements/README.md) | Regenerate the two PDFs from their sources. Keep generated entries at their existing paths. |
| Content production | [Art](art-direction/), [Grove models](grove-models.md), [audio](audio/), [UI migration](ui/menu-migration-matrix.md), [Quest UI study](quest-ui/README.md) | Preserve licensing, catalogs, source references and review assets. |
| Release | [Release process](architecture/branching-and-release.md), [submission checklist](store-submission/checklist.md) | Confirm build, platform, policy and support claims for each submission. |
| Planning | [Roadmap](roadmap/), [implementation notes](plans/), [proposals](proposals/) | Move accepted requirements into their governing ruleset or decision record. |

For local review, generate captures under `TestResults/`. A passing Editor test does not establish headset acceptance. Identify the exact build and device for each physical result.
