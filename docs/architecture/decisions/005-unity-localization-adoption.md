# ADR 005: Unity Localization

## Decision

Use `com.unity.localization` with the shared `UI` string table collection.
Stable keys, translator comments and Smart Strings support translation
without compiling a new string dictionary. Keep localized display text
separate from canonical IDs. Resolve generated canonical keys through the
catalog and retain a readable fallback for missing labels.

Bind static UI Toolkit text in UXML and resolve dynamic text through
`UiText`. Pass quantities as numbers and format identifiers such as ports
invariantly. Use explicit locales for editor and batch paths that do not run
locale selection. Complete package initialization before synchronous editor
lookup and resolve by table and entry so missing data stays distinguishable
from literal text.

Build Addressables content for players. Keep translator metadata and
pseudo-localized layout checks in the localization workflow. Review unbound
UXML text through the test allowlist.
