#!/usr/bin/env bash
# check_resident_builds.py calls this from its fresh temporary directory.
# Keep WebExtract and its shared libraries in the image used by Unity Builder.
set -euo pipefail
[[ $# == 1 && "$1" == "$PWD/data.unity3d" && -f "$1" && ! -L "$1" ]]
[[ "$PWD" == */BlockiverseAudio-* && "$PWD" != *,* ]]
[[ "$UNITY_ANDROID_IMAGE" =~ ^unityci/editor:[a-zA-Z0-9._-]+@sha256:[a-f0-9]{64}$ ]]

# Only the disposable copy of the bundle is mounted. Do not forward the
# checkout, any environment files, the Docker socket or runner credentials.
exec docker run --rm --pull=never --network=none --read-only \
    --user "$(id -u):$(id -g)" --cap-drop=ALL --security-opt=no-new-privileges \
    --tmpfs /tmp:rw,nosuid,nodev,noexec,size=64m \
    --mount "type=bind,source=$PWD,target=/review" --workdir /review \
    --entrypoint /bin/sh "$UNITY_ANDROID_IMAGE" -ec '
        tool="$(find /opt -type f -path "*/Editor/Data/Tools/WebExtract" -print)"
        test -x "$tool"
        exec "$tool" /review/data.unity3d
    '
