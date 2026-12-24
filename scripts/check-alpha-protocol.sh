#!/usr/bin/env bash
set -euo pipefail
protocol="$(sed -nE 's/^[[:space:]]*public const int ApprovalPayloadProtocolVersion = ([0-9]+);[[:space:]]*$/\1/p' Assets/Blockiverse/Scripts/Networking/BlockiverseNetworkSession.cs)"
if [[ "$protocol" != 12 ]]; then
  echo "::error::Independent hand equipment and simulation snapshots require the protocol 12 approval handshake." >&2
  exit 1
fi
echo "$protocol"
