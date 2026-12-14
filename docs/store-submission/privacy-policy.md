# Blockiverse privacy policy source

The [Blockiverse privacy policy](https://blockiversevr.com/privacy/) is maintained
in the companion website. The [beta review](beta-readiness-2026-12-13.md)
distinguishes the live page from local changes awaiting publication.

Use that URL in Meta Developer Dashboard privacy policy fields and store review materials.
Keep a single public policy on the website. Review this [data inventory](data-and-safety.md)
against the actual release and the public page.

## Store submission checklist note

- Recheck the HTTPS page and its deletion and support links after the approved website update.
- Confirm the public page still discloses Meta platform data, user age category handling,
  local game data, LAN multiplayer, local logs, the Android engine diagnostics setting,
  the SDK project identifier, the absence of ads and gameplay analytics,
  and deletion request instructions.
- Update the website privacy page first whenever shipped behavior changes.
- Verify self-hosted server identity checks, network transport, retained world and inventory
  records, controller contact and avatar pose exchange, player reporting and deletion against the
  actual release configuration.
- Before enabling [Quest invitations](../plans/quest-social-sessions.md), add the specific
  social purposes, recipients, joinability, destination and opaque session reference, platform
  handling, expiry and opt-out to the website and submission. The shipping build keeps this feature off.

### Draft disclosure for the optional invite build

When you choose Invite on Quest, Blockiverse sends Meta a multiplayer destination,
a temporary random lobby identifier and whether others can join. Meta handles
recipient selection and delivery under its platform policies. Nearby clients
receive the lobby identifier alongside the normal LAN advertisement. Invited
players can match this identifier to a nearby game. The game does not put a
network address, join code or save name in the Meta invitation. Pending invitations
expire locally after 90 seconds or are dismissed on use or decline. Stop invites
ends local advertising and requests removal of the platform presence. Blockiverse
does not record party audio or import a contact list.
