# Blockiverse Dedicated Server

A self-hosted dedicated server for Blockiverse VR: a headless process that owns the authoritative
world, so it stays up when nobody is wearing a headset and people outside your LAN can join.

It runs the same simulation the in-headset host runs, with no local player, no renderer, and no XR.

Architecture and rationale: [ADR 0007](../../architecture/decisions/0007-self-hosted-dedicated-server.md).

## Before you start

**Upgrade host and clients together.** The join protocol is version 7. The game version,
registry and join protocol must all match. Start a fresh world for living settlements.
Worlds saved before this feature cannot be loaded. Keep earlier worlds and the private
configuration backed up separately. Changing the server address, port or encryption mode may start
a fresh inventory for a returning player. Read the [identity notes](security-posture.md)
before changing how players connect.

**Read [security-posture.md](security-posture.md) before exposing a port.** It is specific about what
the server protects against and, more usefully, what it does not.

**Set a `server.secret` before exposing a port.** Players type it into LAN Multiplayer.
The server verifies a challenge response. The panel explains the default local
plain-text storage. Turning **Remember room passwords** off and confirming removes
those passwords and requires re-entry. Use `security.identity = meta` for per-account
access control and `security.tls.*` for encrypted transport. See the [configuration
guide](configuration.md).

**Four players is the supported ceiling.** `server.max_players` is honoured as you set it, but above
four is unmeasured and unsupported.

## Running the container

The [Compose example](../../../docker-compose.yml) runs as uid 10001 with a read-only
program filesystem. The saved world is in `./world`. The join password is in a
[Compose secret](https://docs.docker.com/compose/how-tos/use-secrets/) mounted at
`/run/secrets/server_config`. Use a private directory with the Compose file. Keep
the secret and the save directory out of Git, issue reports and shared folders.

For a **new** Linux installation with Docker Engine 28 or newer and Compose,
run the following in Bash. Use a unique password you can enter on a headset.

```bash
(
  set -euC
  umask 077
  mkdir world
  read -rsp 'New server password ' join_secret
  printf '\n'
  test -n "$join_secret"
  printf 'server.secret = %s\n' "$join_secret" > .blockiverse-server.conf
  sudo chown 10001:10001 world .blockiverse-server.conf
)
```

If you already have a world, keep it in place. Check the ownership of that directory
and its contents. Supply the password in a mode 0600 `.blockiverse-server.conf`
readable by uid 10001. Compose requires a nonempty `server.secret` even on upgrades.
The secret gates entry. It does not encrypt traffic.

With that setup complete, check a local launch.

```sh
docker compose up -d
docker compose logs -f
docker compose exec server blockiverse-server-admin status
```

Docker [publishes the UDP port on loopback](https://docs.docker.com/engine/network/port-publishing/)
by default in this example. To allow headsets on a trusted LAN, set
`BLOCKIVERSE_BIND_ADDRESS` to the server computer's private IPv4 address and run
`docker compose up -d` again. Keep the value in the deployment's local `.env` across
restarts. Limit inbound UDP 7777 to that LAN. Do not forward it to the internet
without reviewing [transport security](security-posture.md).

When forwarding a different host port to UDP 7777, clients must dial the host port.
The signed connection data contains that destination. The server validates the field
and keeps listening on its configured internal port. A different client address or
port also selects a different saved reconnect identity.

To stop cleanly, ask the server to save and exit. Compose retries a crash up to three
times. A clean stop stays down until you start it again.

```sh
docker compose exec server blockiverse-server-admin stop
```

`docker compose stop` also works and the server still saves, but the admin `stop` is preferred: it
drives the save-then-mark-clean path deliberately rather than depending on signal delivery.

## Installing on Linux

Download `blockiverse-server-<version>-linux-x86_64.tar.gz` from the releases page and **verify the
checksum before extracting** — this is a binary you are about to run as a service:

```sh
sha256sum -c blockiverse-server-<version>-linux-x86_64.tar.gz.sha256
tar -xzf blockiverse-server-<version>-linux-x86_64.tar.gz
cd blockiverse-server
sudo ./install.sh
```

`install.sh` installs the player to `/opt/blockiverse-server`, creates the unprivileged
`blockiverse` system user, puts the world in `/var/lib/blockiverse-server`, writes a starter
config to `/etc/blockiverse-server/blockiverse-server.properties`, installs the
`blockiverse-server-admin` helper, and registers a systemd unit.

The installer leaves the service stopped. Open the configuration and set `server.secret`.
The starter file sets `security.require_secret = true`. Check [security-posture.md](security-posture.md)
and restrict network access before starting.

```sh
sudoedit /etc/blockiverse-server/blockiverse-server.properties
sudo systemctl enable --now blockiverse-server
```

`enable` is what makes it come back after a reboot. Watch it with
`journalctl -u blockiverse-server -f`.

Override the locations with environment variables if the defaults do not suit you:

```sh
sudo INSTALL_DIR=/srv/blockiverse WORLD_DIR=/srv/blockiverse-world ./install.sh
```

For an upgrade, use the same paths with a new verified archive. Choose separate absolute
paths under root-owned directories, without links or spaces. The installer stages the program
beside the destination, checks the existing installation and replaces the old program.
Move extra files out of the program directory before upgrading. It preserves the existing
configuration and world. Review older configurations for an empty password.

```sh
sudo systemctl stop blockiverse-server
sudo ./install.sh
sudo systemctl start blockiverse-server
```

Remember that clients must be on the same version, so upgrading the server means shipping the
matching client build too.

### Running it without installing

For a quick trial, or on a machine without systemd, run the binary directly:

```sh
./BlockiverseServer -batchmode -nographics --world-dir ./world --server-listen-address 127.0.0.1
```

`-batchmode -nographics` are required: there is no display, and without them the player looks for
one. Everything after those reaches the server's own option parser. Nothing restarts it if it
exits, which is the whole reason the systemd path exists.

Create `blockiverse-server.properties` beside the binary to avoid repeating flags:

```ini
server.name = My Server
server.listen_address = 127.0.0.1
server.port = 7777
world.dir = ./world
persistence.autosave_seconds = 60
```

An unknown key in that file is fatal — the server exits `78` naming the key rather than starting
with a setting you believed you had applied. Full settings reference:
[configuration.md](configuration.md).

## Connecting from a headset

In the multiplayer menu, enter the server's address. LAN discovery finds servers on your own
subnet automatically; for anything else, type it:

```
192.168.1.20          uses the default port 7777
play.example.com      a hostname
10.0.0.5:7788         a non-default port
```

Servers you join successfully are remembered, most recent first, so you only type an address once.

### Reaching a server over the internet

For remote players, prefer a private VPN with an access list. Bind the server or Docker
port to that interface, enable DTLS, require a strong join password and allow only the
game port (UDP 7777 by default) through the firewall. Keep the administration socket local.
See [security-posture.md](security-posture.md) for trust and identity limitations.

## Backing up the world

The world directory is the only thing you cannot rebuild. Copy it while the server is stopped, or
immediately after an admin `save`:

```sh
docker compose exec server blockiverse-server-admin save
tar -czf "blockiverse-world-$(date +%Y%m%d).tar.gz" world
```

Restore by stopping the server, replacing the directory, and starting it again.

If the server logs a warning about a missing clean-shutdown marker at boot, the previous run ended
without saving and up to one autosave interval of progress may be gone. That is what the marker is
for — an unclean stop should be visible, not silent.

## Administering a running server

```
help    status    list    save    stop
kick <clientId>   ban <playerId>   unban <playerId>
```

Commands reach the server two ways: standard input (under `docker run -it` or a foreground shell)
or a Unix socket at `<world.dir>/admin.sock`. Under systemd and `docker run -d` there is no stdin,
so the socket is the only route.

After a systemd install, use the helper:

```sh
sudo blockiverse-server-admin status
sudo blockiverse-server-admin list
sudo blockiverse-server-admin save
```

`list` prints both ids — the numeric client id that `kick` takes, and the player id that `ban`
takes. Banning also disconnects the player if they are currently connected.

In a container, the same helper is on the PATH:

```sh
docker compose exec server blockiverse-server-admin status
```

The server creates a local Unix socket with mode 0600. Keep the world directory private to the
server account. The installer creates it with mode 0700. One consequence of the socket living inside the
world directory: a very deep `world.dir` can exceed the operating system's ~104-byte limit on Unix
socket paths, and the server logs a warning naming `admin.socket_path` as the fix.

## Reporting problems

Include the server version, your configuration file, and the relevant log output. Performance reports above four players are expected rather than actionable.
