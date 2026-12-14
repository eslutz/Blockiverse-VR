#!/usr/bin/env bash
# Exercise the Linux package installer entirely inside a disposable server image.
# No host mounts, network, service manager, credentials or privileged container.
set -euo pipefail
image="${1:?Local server image or image ID required}"
cd "$(dirname "$0")"
tar -cf - install.sh blockiverse-server.service blockiverse-server-admin.sh |
  docker run --rm -i --pull=never --network=none --security-opt=no-new-privileges:true \
    --user 0 --entrypoint /bin/bash -- "$image" -euo pipefail -c '
mkdir -p /srv/source /etc/systemd/system
cd /srv/source
tar -xf -
# A small player fixture keeps the installer test independent of engine startup.
printf "player one\n" > BlockiverseServer
touch UnityPlayer.so
mkdir BlockiverseServer_Data
touch BlockiverseServer_Data/old.dll
printf "#!/bin/sh\ncase \$1 in is-active) exit 3;; daemon-reload) exit 0;; *) exit 1;; esac\n" > /usr/local/bin/systemctl
chmod +x /usr/local/bin/systemctl
export INSTALL_DIR=/srv/game WORLD_DIR=/srv/world CONFIG_DIR=/srv/config
export SERVER_USER=blockiverse
run_install() { bash ./install.sh >/dev/null; }
expect_rejection() {
  if env "$@" bash ./install.sh >/dev/null 2>&1; then
    echo "Installer unexpectedly accepted $*" >&2
    exit 1
  fi
}

run_install
cfg="$CONFIG_DIR/blockiverse-server.properties"
unit=/etc/systemd/system/blockiverse-server.service
test "$(stat -c %a:%U "$WORLD_DIR")" = 700:blockiverse
test "$(stat -c %a:%U:%G "$cfg")" = 640:root:blockiverse
grep -qx "security.require_secret = true" "$cfg"
grep -qx "WorkingDirectory=$INSTALL_DIR" "$unit"
grep -qx "Environment=HOME=$WORLD_DIR" "$unit"
grep -qx "ReadWritePaths=$WORLD_DIR" "$unit"
runuser -u blockiverse -- test -x "$INSTALL_DIR/BlockiverseServer"
runuser -u blockiverse -- test ! -w "$INSTALL_DIR/BlockiverseServer"
runuser -u blockiverse -- test -r "$cfg"
runuser -u blockiverse -- touch "$WORLD_DIR/save.fixture"
echo "# retained" >> "$cfg"

expect_rejection INSTALL_DIR=/srv
expect_rejection INSTALL_DIR=/srv/../srv
expect_rejection INSTALL_DIR="$WORLD_DIR"
expect_rejection WORLD_DIR="$INSTALL_DIR/world"
expect_rejection INSTALL_DIR=/srv/source
expect_rejection SERVER_USER=root
ln -s "$INSTALL_DIR" /srv/link
expect_rejection INSTALL_DIR=/srv/link
touch "$INSTALL_DIR/keep"
expect_rejection INSTALL_DIR=/srv/game
test -f "$INSTALL_DIR/keep"
mv "$INSTALL_DIR/keep" /srv/keep
ln -s "$WORLD_DIR" BlockiverseServer_Data/linked
expect_rejection INSTALL_DIR=/srv/game
test -f "$INSTALL_DIR/BlockiverseServer_Data/old.dll"
mv BlockiverseServer_Data/linked /srv/linked
mv BlockiverseServer_Data/old.dll BlockiverseServer_Data/new.dll
printf "player two\n" > BlockiverseServer
run_install
grep -qx "player two" "$INSTALL_DIR/BlockiverseServer"
test ! -e "$INSTALL_DIR/BlockiverseServer_Data/old.dll"
test -f "$INSTALL_DIR/BlockiverseServer_Data/new.dll"
test -f "$WORLD_DIR/save.fixture"
grep -qx "# retained" "$cfg"
test -z "$(find /srv -maxdepth 1 -name ".blockiverse-install.*" -print -quit)"
echo "Passed installer, path rejection, ownership, upgrade and world preservation checks"
'
