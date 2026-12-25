#!/bin/bash
# Installs into a root file system the access to Lux OS that does not need the browser: the support SSH access, the
# LAN-only firewall and the choice of the Wi-Fi card. With the lux-console binary, also the console: the program, its
# fonts and the boot splash. Each comes with its systemd units and configuration.
# Usage: install.sh <root> [<lux-console binary>]
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
root=$1
binary=${2:-}

install -D -m 0755 "$here/bin/luxos-lan-firewall" "$root/usr/sbin/luxos-lan-firewall"
install -D -m 0755 "$here/bin/nm-dispatcher-lux-lan" "$root/usr/lib/NetworkManager/dispatcher.d/90-lux-lan"
install -D -m 0755 "$here/bin/nm-dispatcher-lux-wifi" "$root/usr/lib/NetworkManager/dispatcher.d/80-lux-wifi"
install -D -m 0755 "$here/bin/luxos-ssh" "$root/usr/sbin/luxos-ssh"
install -D -m 0644 "$here/config/sshd_config" "$root/etc/ssh/sshd_config.d/lux.conf"
install -D -m 0644 "$here/config/pam-sshd" "$root/etc/pam.d/sshd"
install -D -m 0440 "$here/config/sudoers" "$root/etc/sudoers.d/lux"
install -D -m 0644 "$here/config/sysusers.conf" "$root/usr/lib/sysusers.d/lux-support.conf"

install -d "$root/usr/lib/systemd/system"
install -m 0644 -t "$root/usr/lib/systemd/system" "$here/units/lux-sshd.service" "$here/units/lux-lan-firewall.service"
install -D -m 0644 "$here/config/lux-access.preset" "$root/usr/lib/systemd/system-preset/20-lux-access.preset"
install -D -m 0644 "$here/config/logind.conf" "$root/usr/lib/systemd/logind.conf.d/lux-console.conf"
# Ctrl+Alt+Del does nothing, also pressed seven times in a row; the preset keeps reboot.target from taking the name
# back through its alias
install -D -m 0644 "$here/config/system.conf" "$root/usr/lib/systemd/system.conf.d/lux-console.conf"
install -d "$root/etc/systemd/system"
ln -sfn /dev/null "$root/etc/systemd/system/ctrl-alt-del.target"

[[ -n $binary ]] || exit 0

install -D -m 0755 "$binary" "$root/usr/bin/lux-console"
install -d "$root/usr/share/lux/console/fonts"
install -m 0644 -t "$root/usr/share/lux/console/fonts" "$here/fonts/Geist.ttf" "$here/fonts/GeistMono.ttf" "$here/fonts/OFL.txt"
install -D -m 0755 "$here/bin/ethernet-dhcp" "$root/usr/lib/lux/console/ethernet-dhcp"
install -m 0644 -t "$root/usr/lib/systemd/system" "$here/units/lux-console.service" "$here/units/lux-console-menu.service"
install -D -m 0644 "$here/config/lux-console.preset" "$root/usr/lib/systemd/system-preset/20-lux-console.preset"

install -D -m 0644 "$here/config/plymouthd.conf" "$root/etc/plymouth/plymouthd.conf"
install -d "$root/usr/share/plymouth/themes/lux"
install -m 0644 -t "$root/usr/share/plymouth/themes/lux" "$here/plymouth/lux.plymouth" "$here/plymouth/lux.script"
"$binary" splash "$root/usr/share/plymouth/themes/lux"
