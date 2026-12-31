#!/usr/bin/env bash
set -euo pipefail
protocol="$(sed -nE 's/^[[:space:]]*public const int ApprovalPayloadProtocolVersion = ([0-9]+);[[:space:]]*$/\1/p' Assets/Blockiverse/Scripts/Networking/BlockiverseNetworkSession.cs)"
if [[ "$protocol" != 16 ]]; then
  echo "::error::World options and synchronized lantern state require the protocol 16 approval handshake." >&2
  exit 1
fi
echo "$protocol"
