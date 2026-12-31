# Development

Follow [contribution guidance](../../CONTRIBUTING.md) and the [project instructions](../../CLAUDE.md). Check the pinned [Unity version](../../ProjectSettings/ProjectVersion.txt) and [packages](../../Packages/manifest.json). Use [test selection](../validation/README.md) during iteration and the full release gates for candidates.

## Player reference build

From the repository root run the following in order.

```sh
python scripts/field_guide.py
python scripts/field_guide.py --check
python scripts/art/generate-people-guide.py
python scripts/art/generate-field-reference.py
python scripts/art/check-field-guides.py
```

Keep the generated Markdown, both PDFs and their corresponding sources in the same change.
