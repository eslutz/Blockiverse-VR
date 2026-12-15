#!/usr/bin/env bash
# Install the Blockiverse dedicated server as a systemd service on Linux x86-64.
#
# Run this from inside the extracted release archive:
#
#   tar -xzf blockiverse-server-<version>-linux-x86_64.tar.gz
#   cd blockiverse-server
#   sudo ./install.sh
#
# What it does, and deliberately does not do:
#   - installs the player to /opt/blockiverse-server (replaced wholesale on upgrade)
#   - creates the unprivileged system user `blockiverse`
#   - creates the world directory /var/lib/blockiverse-server and NEVER touches it again, so
#     re-running this to upgrade is safe
#   - writes /etc/blockiverse-server/blockiverse-server.properties only if it does not exist,
#     so your settings survive an upgrade
#   - installs the unit but does NOT start the server: read the config and the security posture
#     first, then start it yourself
#
# Override paths with INSTALL_DIR, WORLD_DIR, CONFIG_DIR, SERVER_USER.
#
# Exit codes: 1 not root, 2 wrong directory / missing files, 3 unsupported system.
set -euo pipefail

INSTALL_DIR="${INSTALL_DIR:-/opt/blockiverse-server}"
WORLD_DIR="${WORLD_DIR:-/var/lib/blockiverse-server}"
CONFIG_DIR="${CONFIG_DIR:-/etc/blockiverse-server}"
SERVER_USER="${SERVER_USER:-blockiverse}"
SERVER_GROUP="$SERVER_USER"
UNIT_PATH="/etc/systemd/system/blockiverse-server.service"
ADMIN_PATH="/usr/local/bin/blockiverse-server-admin"
SOURCE_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

die() { echo "$@" >&2; exit "${EXIT_CODE:-2}"; }

if [ "$(id -u)" -ne 0 ]; then
  EXIT_CODE=1 die "This installer must run as root. Try: sudo ./install.sh"
fi

# These values also appear verbatim in a systemd unit. Require separate, canonical
# paths under administrator-controlled parents. Never follow links on upgrade.
umask 077
[[ "$SERVER_USER" =~ ^[a-z_][a-z0-9_-]{0,30}$ && "$SERVER_USER" != root ]] ||
  die "Use a dedicated non-root server account."
check_destination() {
  local path="$1" parent mode
  [[ "$path" =~ ^(/[a-zA-Z0-9_.+-]+){2,}$ && "$(realpath -m -- "$path")" == "$path" ]] ||
    die "Expected an absolute, canonical install path with no links, spaces or special characters."
  [[ ! -L "$path" && ( ! -e "$path" || -d "$path" ) ]] || die "Unsafe destination: $path"
  parent="$(dirname "$path")"
  while [ "$parent" != / ]; do
    if [ -e "$parent" ]; then
      mode="$(stat -c %a "$parent")"
      [[ -d "$parent" && "$(stat -c %u "$parent")" == 0 ]] && (( (8#$mode & 022) == 0 )) ||
        die "Parent $parent must be a private or read-only root-owned directory."
    fi
    parent="$(dirname "$parent")"
  done
}
for path in "$INSTALL_DIR" "$WORLD_DIR" "$CONFIG_DIR"; do
  check_destination "$path"
done
separate_paths() {
  [[ "$1/" != "$2/"* && "$2/" != "$1/"* ]] || die "Program, data, configuration and source directories must be separate."
}
separate_paths "$INSTALL_DIR" "$WORLD_DIR"
separate_paths "$INSTALL_DIR" "$CONFIG_DIR"
separate_paths "$CONFIG_DIR" "$WORLD_DIR"
separate_paths "$INSTALL_DIR" "$SOURCE_DIR"
if [ -d "$INSTALL_DIR" ] && [ -n "$(find "$INSTALL_DIR" -mindepth 1 -maxdepth 1 -print -quit)" ]; then
  [[ -f "$INSTALL_DIR/BlockiverseServer" && -f "$INSTALL_DIR/UnityPlayer.so" &&
     -d "$INSTALL_DIR/BlockiverseServer_Data" ]] || die "Existing path is not a Blockiverse installation."
  # Only the program files below are replaceable. Keep user files out of the upgrade.
  unexpected="$(find "$INSTALL_DIR" -mindepth 1 -maxdepth 1 \
    ! -name BlockiverseServer ! -name UnityPlayer.so ! -name BlockiverseServer_Data \
    ! -name README.md ! -name configuration.md ! -name security-posture.md ! -name SERVER-EULA.md -print -quit)"
  [ -z "$unexpected" ] || die "Move extra files out of $INSTALL_DIR before upgrading."
fi
CONFIG_FILE="$CONFIG_DIR/blockiverse-server.properties"
[[ ! -L "$CONFIG_FILE" && ( ! -e "$CONFIG_FILE" || -f "$CONFIG_FILE" ) ]] || die "Invalid config file."
[[ ! -L "$ADMIN_PATH" && ! -L "$UNIT_PATH" ]] || die "Refusing to replace a linked helper or unit."

for required in BlockiverseServer UnityPlayer.so BlockiverseServer_Data blockiverse-server-admin.sh blockiverse-server.service; do
  [ -e "$SOURCE_DIR/$required" ] && [ ! -L "$SOURCE_DIR/$required" ] || die \
    "Missing '$required' beside this script. Run it from inside the extracted archive directory."
done

command -v systemctl >/dev/null 2>&1 || EXIT_CODE=3 die \
  "systemctl not found. This installer targets systemd Linux; run the binary directly instead:
  $SOURCE_DIR/BlockiverseServer -batchmode -nographics --world-dir <dir>"

if [ "$(uname -m)" != "x86_64" ]; then
  EXIT_CODE=3 die "This build is Linux x86-64 only; this machine reports $(uname -m)."
fi

[ -f "$SOURCE_DIR/BlockiverseServer" ] && [ -f "$SOURCE_DIR/UnityPlayer.so" ] &&
  [ -d "$SOURCE_DIR/BlockiverseServer_Data" ] || die "Invalid player layout."
if systemctl is-active --quiet blockiverse-server.service; then
  die "Stop blockiverse-server.service before upgrading."
fi

echo "Installing the Blockiverse dedicated server"
echo "  program: $INSTALL_DIR"
echo "  world:   $WORLD_DIR"
echo "  config:  $CONFIG_DIR"

if ! getent group "$SERVER_GROUP" >/dev/null; then
  groupadd --system "$SERVER_GROUP"
  echo "  created group $SERVER_GROUP"
fi

if ! getent passwd "$SERVER_USER" >/dev/null; then
  useradd --system --gid "$SERVER_GROUP" --home-dir "$WORLD_DIR" \
          --no-create-home --shell /usr/sbin/nologin "$SERVER_USER"
  echo "  created user $SERVER_USER"
fi

[ "$(id -u "$SERVER_USER")" -ne 0 ] && [ "$(getent group "$SERVER_GROUP" | cut -d: -f3)" -ne 0 ] ||
  die "Server account and group must be unprivileged."
if [ -d "$WORLD_DIR" ] && [ "$(stat -c %u "$WORLD_DIR")" != "$(id -u "$SERVER_USER")" ]; then
  die "Existing world must already belong to $SERVER_USER. Check its path and permissions."
fi
if [ -d "$CONFIG_DIR" ]; then
  mode="$(stat -c %a "$CONFIG_DIR")"
  [[ "$(stat -c %u "$CONFIG_DIR")" == 0 ]] && (( (8#$mode & 022) == 0 )) ||
    die "Configuration directory must be root-owned and writable only by root."
fi

# Stage the complete program beside its destination. Only a directory created
# by this invocation is eligible for recursive cleanup.
parent="$(dirname "$INSTALL_DIR")"
(umask 022; mkdir -p "$parent" "$(dirname "$WORLD_DIR")" "$(dirname "$CONFIG_DIR")")
stage="$(mktemp -d -- "$parent/.blockiverse-install.XXXXXXXX")"
installed=false
cleanup() {
  if [ "$installed" != true ] && [ -d "$stage/previous" ]; then
    if [ -e "$INSTALL_DIR" ] || ! mv -T -- "$stage/previous" "$INSTALL_DIR"; then
      echo "Recovery copy preserved in $stage/previous" >&2
      return 1
    fi
  fi
  [[ "$stage" == "$parent"/.blockiverse-install.???????? && ! -L "$stage" ]] || return 1
  rm -rf --one-file-system -- "$stage"
}
trap cleanup EXIT
mkdir "$stage/player"
cp -R -- "$SOURCE_DIR/BlockiverseServer" "$SOURCE_DIR/UnityPlayer.so" \
  "$SOURCE_DIR/BlockiverseServer_Data" "$stage/player/"
for doc in README.md configuration.md security-posture.md SERVER-EULA.md; do
  [ -f "$SOURCE_DIR/$doc" ] && cp -- "$SOURCE_DIR/$doc" "$stage/player/"
done
[ -z "$(find "$stage/player" ! -type d ! -type f -print -quit)" ] ||
  die "The staged player contains links or special files."
chmod -R u=rwX,go=rX "$stage/player"
chmod 755 "$stage/player/BlockiverseServer"

if [ ! -d "$WORLD_DIR" ]; then
  install -d -o "$SERVER_USER" -g "$SERVER_GROUP" -m 0700 "$WORLD_DIR"
fi
if [ ! -d "$CONFIG_DIR" ]; then
  install -d -o root -g "$SERVER_GROUP" -m 0750 "$CONFIG_DIR"
fi

if [ -f "$CONFIG_FILE" ]; then
  echo "  kept existing $CONFIG_FILE"
else
  cat > "$CONFIG_FILE" <<EOF
# Blockiverse dedicated server configuration.
# Full reference: $INSTALL_DIR/configuration.md
#
# An unknown key here is FATAL and the server exits 78 rather than starting with a setting you
# thought you had set. A typo is reported by name, with a suggestion.

server.name = Blockiverse Server
server.port = 7777
server.listen_address = 0.0.0.0

# Four players is the supported ceiling. Higher is honoured, unmeasured, and your risk.
server.max_players = 4

# Enter a unique password before the first start. Reuse it only with this server.
server.secret =
security.require_secret = true

world.dir = $WORLD_DIR

# 60s bounds how much progress a crash can cost.
persistence.autosave_seconds = 60
persistence.save_on_stop = true

log.level = info
log.format = text
EOF
  chmod 640 "$CONFIG_FILE"
  chown root:"$SERVER_GROUP" "$CONFIG_FILE"
  echo "  wrote $CONFIG_FILE"
fi

# Rewrite the unit's paths so non-default overrides actually work.
sed -e "s#^WorkingDirectory=.*#WorkingDirectory=$INSTALL_DIR#" \
    -e "s#^Environment=HOME=.*#Environment=HOME=$WORLD_DIR#" \
    -e "s#^Environment=XDG_CONFIG_HOME=.*#Environment=XDG_CONFIG_HOME=$WORLD_DIR/.config#" \
    -e "s#^ExecStart=.*#ExecStart=$INSTALL_DIR/BlockiverseServer -batchmode -nographics --config $CONFIG_FILE#" \
    -e "s#^ReadWritePaths=.*#ReadWritePaths=$WORLD_DIR#" \
    -e "s#^ExecStop=.*#ExecStop=-$ADMIN_PATH --socket $WORLD_DIR/admin.sock stop#" \
    -e "s#^User=.*#User=$SERVER_USER#" \
    -e "s#^Group=.*#Group=$SERVER_GROUP#" \
    "$SOURCE_DIR/blockiverse-server.service" > "$stage/service"

if [ -d "$INSTALL_DIR" ]; then
  mv -T -- "$INSTALL_DIR" "$stage/previous"
fi
mv -T -- "$stage/player" "$INSTALL_DIR"
installed=true
install -T -m 755 "$SOURCE_DIR/blockiverse-server-admin.sh" "$ADMIN_PATH"
install -T -m 644 "$stage/service" "$UNIT_PATH"
systemctl daemon-reload

cat <<EOF

Installed. The server is NOT running yet, on purpose.

1. Read the security posture before exposing a port:
     less $INSTALL_DIR/security-posture.md

2. Review the configuration and set server.secret before first start. Existing settings are preserved.
     sudoedit $CONFIG_FILE

3. Start it, and have it come back after a reboot:
     sudo systemctl enable --now blockiverse-server
     sudo systemctl status blockiverse-server
     sudo journalctl -u blockiverse-server -f

4. Administer it:
     sudo blockiverse-server-admin status
     sudo blockiverse-server-admin list
     sudo blockiverse-server-admin save

The world lives in $WORLD_DIR and is never modified by this installer, so re-running it to
upgrade is safe. Back that directory up; it is the only thing you cannot rebuild.

Clients must be on the SAME version as this server or every join is refused.
EOF
