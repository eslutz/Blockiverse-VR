#!/usr/bin/env bash
set -euo pipefail
protocol="$(sed -nE 's/^[[:space:]]*public const int ApprovalPayloadProtocolVersion = ([0-9]+);[[:space:]]*$/\1/p' Assets/Blockiverse/Scripts/Networking/BlockiverseNetworkSession.cs)"
if [[ "$protocol" != 1 ]]; then
  echo "::error::Keep the approval protocol at 1 until the first official release." >&2
  exit 1
fi
echo "$protocol"
