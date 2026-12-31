# Multiplayer validation

Use the [networking rules](../game-design/rulesets/voxel_multiplayer_networking_ruleset.md) and [server security policy](../engineering/server/security-posture.md). Record game, protocol, seed and platform for every peer.

1. Start a host and guest. Check matching generation, inventory ownership, station state, movement and replicated weather. Reject mismatched versions.
2. Exercise a late join and resync during growth and sleep. Compare clock, inventory, world state and the next transition. Reload after an interrupted save.
3. Mine under a frontier find. Verify removal, landing and source clearing with a connected guest, including a landing in the mined cell. Unload and revisit the column. Check paired beds across the core boundary.
4. On dedicated Survival, verify that changing reconnect credentials cannot repeat a grant for the same verified account or allowlisted GUID. A shared secret alone grants no kit. Test unauthorized joins and restored bags.
5. Verify both Everlight rules, shared crafting, combat, refueling, smoke and role assignments. Compare both views under latency and packet loss. Record active-edit bandwidth.
6. Repeat on the intended hardware. Keep Editor, simulator, server and paired Quest results separate.
