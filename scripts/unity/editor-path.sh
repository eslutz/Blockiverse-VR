#!/usr/bin/env bash
# Sourced by the local validation and build scripts after setting PROJECT_ROOT.
EDITOR_VERSION="$(sed -n 's/^m_EditorVersion: //p' "$PROJECT_ROOT/ProjectSettings/ProjectVersion.txt" | tr -d '\r')"
if [[ -z "${UNITY_EDITOR:-}" ]]; then
  case "$(uname -s)" in
    MINGW*|MSYS*) UNITY_EDITOR="$(cygpath -u "${ProgramFiles:-C:/Program Files}")/Unity/Hub/Editor/$EDITOR_VERSION/Editor/Unity.exe" ;;
    Linux) UNITY_EDITOR="$HOME/Unity/Hub/Editor/$EDITOR_VERSION/Editor/Unity" ;;
    *) UNITY_EDITOR="/Applications/Unity/Hub/Editor/$EDITOR_VERSION/Unity.app/Contents/MacOS/Unity" ;;
  esac
fi
