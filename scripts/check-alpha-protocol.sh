#!/usr/bin/env bash
set -euo pipefail
protocol="$(sed -nE 's/^[[:space:]]*public const int ApprovalPayloadProtocolVersion = ([0-9]+);[[:space:]]*$/\1/p' Assets/Blockiverse/Scripts/Networking/BlockiverseNetworkSession.cs)"
if [[ "$protocol" != 13 ]]; then
  echo "::error::Directional stairs and survival placement require the protocol 13 approval handshake." >&2
  exit 1
fi
echo "$protocol"
