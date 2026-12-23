# Lux OS console

The local console of Lux OS: the boot splash, the screen with the mark and the addresses on the first virtual
terminal, the recovery menu on the second one, the support SSH access shared with the control panel, and the
firewall that keeps the control panel and SSH reachable from the LAN only.

| Path | Content |
|---|---|
| `src/` | `lux-console`, in C: a vector rasterizer for the mark and the L frame, Geist text through FreeType, the framebuffer of the virtual terminal |
| `fonts/` | Geist and Geist Mono, variable, with their licence (SIL OFL 1.1) |
| `bin/luxos-ssh` | The support SSH access |
| `bin/ethernet-dhcp` | Sets the Ethernet connections back to automatic addressing |
| `bin/luxos-lan-firewall` | Keeps TCP ports reachable from the LAN only |
| `bin/nm-dispatcher-lux-lan` | Follows the LAN prefixes when the network changes |
| `units/` | `lux-console.service` (tty1), `lux-console-menu.service` (tty2), `lux-sshd.service`, `lux-lan-firewall.service` |
| `config/` | Presets, logind, systemd manager, sysusers, sshd, PAM, sudoers and Plymouth configuration |
| `plymouth/` | The `lux` Plymouth theme (script plugin); its images are drawn by `lux-console splash` |
| `install.sh` | Installs all of it into a root file system |
| `mkosi/` | The mkosi drop-in that builds `lux-console` and runs `install.sh` |

## Build

```sh
make                                  # needs a C compiler, FreeType and zlib
./install.sh <root> ./lux-console     # installs into a root file system
```

In the system image the drop-in does both, through `Include=` in `image/mkosi.conf`. It adds the packages `libfreetype6`, `openssh-server`, `libpam-pwdfile` and `sudo`, builds with
`gcc`, `make`, `pkg-config`, `libfreetype-dev` and `zlib1g-dev`, and removes the SSH host keys of the build.

The splash appears with `quiet splash` on the kernel command line; `fbcon=font:TER16x32` gives `nmtui` a text size
readable on a 1080p screen.

## Screen

`lux-console screen` runs on tty1. It draws the L frame of the design system, the mark, the name `<host
name>.local` and the address of every installed service, by name and by the IPv4 address of each connected LAN
interface. It reads the name, the addresses and the services every 2 seconds and draws again when they change.
Without a LAN address it shows "Network not connected" and the chip of the foot turns dead. It takes no keys.

The control panel lists the installed services in `/var/lib/lux/console/services.json`:

```json
{"services": ["luxdsp", "lms", "roon"]}
```

| Service | Shown as |
|---|---|
| (always) | Control panel, `http://<name>.local` and `http://<ip>` |
| `luxdsp` | LuxDSP, port 8790 |
| `lms` | LMS, port 9000 |
| `roon` | Roon app |

Without the file the screen shows the control panel only. The panel writes the file whole, through a temporary
file and a rename.

## Recovery menu

`lux-console menu` runs on tty2: Alt+F2 opens it and Alt+F1 goes back to the screen. Arrows and Tab move, Enter
chooses, Escape closes a dialog.

| Item | Action |
|---|---|
| Configure network | `nmtui`, in the colours of the design system |
| Reset Ethernet to DHCP | `ethernet-dhcp` |
| Show addresses | The name and the IPv4 and IPv6 addresses of the LAN interfaces |
| Restart Docker | `systemctl restart docker.service` |
| Enable SSH | Asks a password twice, then `luxos-ssh enable --password-stdin` |
| Disable SSH | `luxos-ssh disable` |
| Reboot, Shut down | `systemctl reboot`, `systemctl poweroff` |

No terminal leads to a shell:
- the terminal is raw, so Ctrl+C, Ctrl+Z and Ctrl+\ send no signal, and the menu ignores those signals anyway;
- systemd restarts both programs if they stop;
- logind starts no login prompt on the other terminals (`NAutoVTs=0`) and `getty@.service` is disabled;
- `nmtui` runs with `VISUAL` and `EDITOR` set to `/usr/bin/true`: its only external program is the editor of the
  JSON configuration of team connections, which then opens nothing. Its terminal is raw as well: Ctrl+C, Ctrl+Z and
  Ctrl+\ are plain keys, and Quit returns to the menu.

Without a framebuffer both programs write plain text on the terminal.

## Support SSH

The console menu and the control panel use the same command, as root on the host (the panel through
`nsenter` into the mount, UTS, IPC, network and PID namespaces of init):

```sh
luxos-ssh enable --password-stdin [--authorized-key "<key>"]...   # password on the first line of stdin
luxos-ssh enable --authorized-key "<key>"
luxos-ssh disable
luxos-ssh status
```

| Exit code | Meaning |
|---|---|
| 0 | Done |
| 1 | Failed (the service did not start or stop, not root) |
| 2 | Wrong usage |
| 3 | Credentials refused: none given, a password shorter than 8 characters or with control characters, a line that is not a public key |

`status` prints one `key=value` per line:

```
state=enabled
active=yes
user=lux
port=22
lan=10.0.2.0/24 fe80::/64
```

- **User.** `lux` (uid 901), with sudo without a password; root cannot log in. The password is the one given to
  `enable`, kept as a SHA-512 crypt hash with the rest of the state and checked through `pam_pwdfile`: the account
  itself has no password.
- **LAN only.** `lux-sshd.service` sends port 22 through the LAN firewall before sshd starts and takes it out once
  sshd stops; sshd itself listens on every address.
- **State.** `/var/lib/lux/ssh` on the data partition: `enabled`, `password`, `authorized_keys`, the host keys
  (generated at the first enable, kept across disable so the fingerprint stays the same) and the home of `lux`.
  With `enabled` present, `lux-sshd.service` starts at every boot.
- **Panel.** The panel tells an access with a password from one with a key by the `password` file.
- **Disable** stops the service, which closes the open sessions, and removes `enabled`, the password and the keys.

## LAN firewall

The control panel (port 80, on the host network), the web interface of the media server (port 9000), LuxDSP (port 8790,
TCP and the UDP of its discovery) and SSH (port 22, while on) accept connections from loopback and from the prefixes
reachable without a router on the Ethernet and Wi-Fi interfaces, IPv4 and IPv6; everything else is dropped. From
outside, LuxDSP is reached through Caddy on 443, which forwards to it over loopback. The other ports, such as 443 and
those of Roon, stay open.

```sh
luxos-lan-firewall refresh         # rewrites the allowed prefixes from the current routes
luxos-lan-firewall guard PORT [tcp|udp]     # sends PORT, TCP by default, through the chain
luxos-lan-firewall unguard PORT [tcp|udp]   # takes PORT out of it
luxos-lan-firewall prefixes        # prints the allowed prefixes
```

| Exit code | Meaning |
|---|---|
| 0 | Done |
| 1 | Failed, or not root |
| 2 | Wrong usage |

- The chain `LUX-LAN` of iptables and ip6tables holds loopback, one `RETURN` per prefix and a final `DROP`; each
  guarded port jumps to it from `INPUT`. Docker leaves `INPUT` alone, so a restart of Docker keeps the rules.
- `lux-lan-firewall.service` builds the chain and guards ports 80, 9000 and 8790 before the network and Docker start:
  until NetworkManager brings a LAN interface up, they accept loopback only.
- The NetworkManager dispatcher rewrites the prefixes when an interface goes up or down or its addresses change, in
  one transaction per family.

## Ctrl+Alt+Del

`ctrl-alt-del.target` is masked and `CtrlAltDelBurstAction=none`: the keys do nothing, however often they are
pressed.
