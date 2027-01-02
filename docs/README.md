# Blockiverse documentation

Start with the [project README](../README.md) for setup. The separate project wiki covers released player guidance.

| Question | Source |
| --- | --- |
| What governs the design? | [Architecture](architecture/README.md), [decisions](architecture/decisions/) and [engineering standards](../CLAUDE.md#quest-runtime-engineering) |
| What should the game do? | [Game design](game-design/README.md) and [implementation matrix](game-design/implementation-matrix.md) |
| How do I produce content? | [Art](content/art/), [models](content/models/grove-models.md), [audio](content/audio/), [UI](content/ui/menu-migration-matrix.md) |
| Where are player references? | [Field Guide](player-guides/field-guide/README.md) and [settlements](player-guides/living-settlements/README.md) |
| How do I develop or operate a server? | [Development](engineering/development.md), [diagnostics](engineering/diagnostics.md), [server](engineering/server/README.md) |
| What needs testing? | [Validation](validation/README.md), [Quest walkthrough](validation/quest-walkthrough.md), [performance](validation/performance.md) |
| What is planned? | [Roadmap](planning/roadmap.md), [active plans](planning/active/), [proposals](planning/proposals/) |
| What is ready to publish? | [Release gates](validation/release-acceptance.md), [build process](engineering/build-and-release.md), [submission](release/store-submission/checklist.md), [compliance](release/compliance/), [privacy](release/privacy/), [release notes](release/release-notes/) |

## Maintenance

Update design requirements and implementation status together. Record architectural decisions with their rationale. Keep repeatable tests here, candidate logs and captures in CI or local `TestResults/`, and certification and compliance receipts with the release. Preserve outstanding findings until retested. Use Git history for superseded plans. Regenerate player references from their sources and check PDF links before publishing.
