#!/usr/bin/env bash
set -euo pipefail
protocol="$(sed -nE 's/^[[:space:]]*public const int ApprovalPayloadProtocolVersion = ([0-9]+);[[:space:]]*$/\1/p' Assets/Blockiverse/Scripts/Networking/BlockiverseNetworkSession.cs)"
if [[ "$protocol" != 11 ]]; then
  echo "::error::Simulation snapshots, body height and stateful edits require the protocol 11 approval handshake." >&2
  exit 1
fi
echo "$protocol"
