"""Boot test of the Lux OS system image, built with a version: the one for PCs under SeaBIOS or OVMF, and the one for the
Raspberry Pi, from the image of its card, on an arm64 machine with the kernel of Debian.

Besides the system, it checks the appliance on it: the panel with its setup wizard on port 80, reached from the LAN and
dropped from the internet, the console with its screen and recovery menu and no shell, the support SSH access, LMS
installed, back after a reboot and uninstalled, and the state of LuxPlayer across the reboot.

Usage: system-image-test.py <image.raw|luxos-rpi.img.xz> <bios|uefi|rpi> <workdir>
"""

import base64
import lzma
import shutil
import subprocess
import sys
import time

from vm import VM, page_from_lan, rpi_boot

BOOT_TIMEOUT = 1800


def check(vm, title, command, expect_success=True, timeout=600):
    status, output = vm.run(command, timeout)
    passed = (status == 0) == expect_success
    print(f"{'PASS' if passed else 'FAIL'}: {title} (exit {status})")
    for line in output.splitlines():
        print(f"    {line}")
    sys.stdout.flush()
    return passed


def outcome(title, passed, detail=""):
    print(f"{'PASS' if passed else 'FAIL'}: {title}")
    if detail:
        print(f"    {detail}")
    sys.stdout.flush()
    return passed


def drawn(vm, path):
    """Whether the display shows a drawing: many colours, as text on one background never has."""
    width, height, pixels = vm.screen(path)
    colours = len({pixels[i:i + 3] for i in range(0, len(pixels), 3 * 7)})
    return width, height, colours


def foreground(vm):
    return vm.run("cat /sys/class/tty/tty0/active")[1].strip()


# A network namespace with a public address (192.0.2.2 and 2001:db8:2::2) and with a private one of another network of the
# home (172.31.0.2 and fd00:2::2), all reached through its end of a veth pair as through a router. The addresses of the
# machine on the pair stay out of the /64 prefixes the firewall lets in.
OUTSIDE = ("ip netns add luxout && ip link add luxout0 type veth peer name luxout1 netns luxout && "
           "ip address add 192.0.2.1/24 dev luxout0 && ip address add fd00:1::1/64 dev luxout0 nodad && "
           "ip link set luxout0 up && ip -n luxout link set luxout1 up && ip -n luxout link set lo up && "
           "ip -n luxout address add 192.0.2.2/24 dev luxout1 && ip -n luxout address add fd00:1::2/64 dev luxout1 nodad && "
           "for a in 172.31.0.2/32 2001:db8:2::2/128 fd00:2::2/128; do ip -n luxout address add $a dev lo; done && "
           "ip route add 172.31.0.2 via 192.0.2.2 && ip route add 2001:db8:2::2 via fd00:1::2 && "
           "ip route add fd00:2::2 via fd00:1::2")
# reach <source> <address of the machine> <port>: the exit code of curl, 28 when the connection is dropped
REACH = ("reach() { ip netns exec luxout curl -s -o /dev/null --max-time 5 --interface $1 http://$2:$3/; code=$?; "
         "echo \"$1 port $3: $code\"; return $code; }")
KEY = "/var/lib/lux/luxtest-key"
# A stand-in of LuxPlayer that keeps its ID as the player does: made once in the state directory systemd gives it
PLAYER = base64.b64encode(b"""#!/bin/sh
[ -s "$STATE_DIRECTORY/player-id" ] || echo "luxplayer-$(od -An -N8 -tx1 /dev/urandom | tr -d ' \\n')" >"$STATE_DIRECTORY/player-id"
exec sleep infinity
""").decode()
SSH = (f"ssh -i {KEY} -o StrictHostKeyChecking=no -o UserKnownHostsFile=/dev/null -o BatchMode=yes "
       "-o ConnectTimeout=10 lux@$(ip -4 -o address show dev $(ip route show default | awk '{print $5}') | "
       "awk '{split($4, a, \"/\"); print a[1]}')")


def lms(button, outcome):
    """Presses a button on the card of LMS in the services page, then the one that confirms, and waits for the outcome."""
    return page_from_lan(outcome, "/services", timeout=1800,
                         press=[("[aria-labelledby=service-Lms]", button), ("dialog[open]", button)])


# LMS answers through the network of the machine
LMS_ANSWERS = "until curl -fsSL -o /dev/null http://127.0.0.1:9000/; do sleep 5; done"


def appliance(vm, workdir, firmware):
    results = [
        check(vm, "image version in os-release, the version of the panel",
              ". /etc/os-release; echo $IMAGE_VERSION; cat /usr/lib/lux/panel/image; "
              "test \"ghcr.io/luxhpa/luxos-panel:$IMAGE_VERSION\" = \"$(cat /usr/lib/lux/panel/image)\""),
        check(vm, "socat", "socat -V | head -2"),
        check(vm, "panel answers on port 80", "until curl -fsS -o /dev/null http://127.0.0.1/; do sleep 5; done; "
              "curl -sS -o /dev/null -w '%{http_code}\\n' http://127.0.0.1/", timeout=1200),
        check(vm, "panel container",
              "docker inspect luxos-panel --format '{{.Config.Image}} privileged={{.HostConfig.Privileged}} "
              "network={{.HostConfig.NetworkMode}} pid={{.HostConfig.PidMode}} restart={{.HostConfig.RestartPolicy.Name}}' | "
              "tee /dev/stderr | grep -qx \"$(cat /usr/lib/lux/panel/image) privileged=true network=host pid=host restart=unless-stopped\""),
        check(vm, "panel lists the services of the console", "cat /var/lib/lux/console/services.json; "
              "grep -qx '{\"services\":\\[\\]}' /var/lib/lux/console/services.json"),
        check(vm, "panel runs the commands of the host", "docker exec luxos-panel nsenter --target 1 --mount --uts --ipc "
              "--net --pid -- luxos-ssh status | tee /dev/stderr | grep -qx state=disabled"),
        check(vm, "panel reads the name of the system image", "docker exec luxos-panel sh -c "
              f"'. /proc/1/root/etc/os-release; echo $IMAGE_ID; test \"$IMAGE_ID\" = {'luxos-rpi' if firmware == 'rpi' else 'luxos'}'"),
    ]
    results.append(outcome("setup wizard in a browser on the LAN", "First setup of Lux OS" in page_from_lan("First setup of Lux OS")))

    results += [
        check(vm, "boot splash", "plymouth-set-default-theme; grep -wq splash /proc/cmdline && "
              "test \"$(systemctl show -P ExecMainStartTimestampMonotonic plymouth-start.service)\" -gt 0"),
        check(vm, "console services", "systemctl is-active lux-console.service lux-console-menu.service lux-lan-firewall.service"),
        check(vm, "no login prompt on the virtual terminals", "pgrep -a agetty; ! pgrep -a agetty | grep -v ttyS0"),
    ]
    width, height, colours = drawn(vm, f"{workdir}/screen-{firmware}.ppm")
    results.append(outcome("screen with the mark and the addresses on tty1",
                           foreground(vm) == "tty1" and colours > 20, f"{width}x{height}, {colours} colours"))

    menu = vm.run("systemctl show -P MainPID lux-console-menu.service")[1].strip()
    vm.press("alt-f2")
    time.sleep(3)
    width, height, colours = drawn(vm, f"{workdir}/menu-{firmware}.ppm")
    results.append(outcome("Alt+F2 opens the recovery menu", foreground(vm) == "tty2" and colours > 20,
                           f"{width}x{height}, {colours} colours"))
    for keys in ("ctrl-c", "ctrl-z", "ctrl-backslash", "ctrl-d"):
        vm.press(keys)
    time.sleep(3)
    results.append(check(vm, "the menu ignores the keys that would stop it",
                         f"test \"$(systemctl show -P MainPID lux-console-menu.service)\" = {menu} && grep -qx tty2 /sys/class/tty/tty0/active"))
    vm.press("alt-f1")
    time.sleep(2)
    results.append(outcome("Alt+F1 goes back to the screen", foreground(vm) == "tty1"))
    vm.press("alt-f3")
    time.sleep(2)
    results.append(outcome("Alt+F3 stays on the screen", foreground(vm) == "tty1"))
    boot = vm.run("cat /proc/sys/kernel/random/boot_id")[1].strip()
    for _ in range(8):
        vm.press("ctrl-alt-delete")
    time.sleep(10)
    results.append(check(vm, "Ctrl+Alt+Del does nothing", f"test \"$(cat /proc/sys/kernel/random/boot_id)\" = {boot}"))

    results += [
        check(vm, "ports 80, 9000, 8790 and 8791 go through the chain of the private sources",
              "guarded=yes; for tool in iptables ip6tables; do for rule in 'tcp 80' 'tcp 9000' 'tcp 8790' 'udp 8790' 'tcp 8791'; do "
              "$tool -S INPUT | grep -- \"-p ${rule% *} -m ${rule% *} --dport ${rule#* } -j LUX-LAN\" || guarded=no; "
              "done; done; test $guarded = yes && iptables -S LUX-LAN && ip6tables -S LUX-LAN"),
        check(vm, "ports 80, 9000, 8790 and 8791 dropped from the internet, other ports open",
              f"{OUTSIDE}; {REACH}; dropped=yes; for port in 80 9000 8790 8791; do "
              "reach 192.0.2.2 192.0.2.1 $port; test $? = 28 || dropped=no; "
              "reach 2001:db8:2::2 [fd00:1::1] $port; test $? = 28 || dropped=no; done; "
              "reach 192.0.2.2 192.0.2.1 443; open=$?; test $dropped = yes && test $open = 7"),
        # Admin listens on IPv4: over IPv6 the refusal, which is not a drop, tells that the chain let the source in
        check(vm, "another private network of the home gets through to port 80",
              f"{REACH}; reach 172.31.0.2 192.0.2.1 80 && {{ reach fd00:2::2 [fd00:1::1] 80; test $? = 7; }}"),
        check(vm, "SSH refuses a short password", "printf 'short\\n' | luxos-ssh enable --password-stdin; test $? = 3"),
        check(vm, "SSH with a password", "printf 'correct horse\\n' | luxos-ssh enable --password-stdin && "
              "luxos-ssh status && test -s /var/lib/lux/ssh/password"),
        check(vm, "SSH with a key, closed to the internet",
              f"rm -f {KEY} {KEY}.pub && ssh-keygen -q -t ed25519 -N '' -f {KEY} && "
              f"luxos-ssh enable --authorized-key \"$(cat {KEY}.pub)\" && luxos-ssh status && "
              f"test ! -e /var/lib/lux/ssh/password && {SSH} sudo -n id -u | grep -x 0 && "
              "iptables -S INPUT | grep -- '--dport 22 -j LUX-LAN' && "
              "! ip netns exec luxout timeout 5 bash -c '</dev/tcp/192.0.2.1/22'"),
        check(vm, "write the state of LuxPlayer",
              f"mkdir -p /var/lib/lux/luxplayer && echo {PLAYER} | base64 -d >/var/lib/lux/luxplayer/luxplayer && "
              "chmod +x /var/lib/lux/luxplayer/luxplayer && systemctl start luxplayer.service && sleep 3 && "
              "systemctl is-active luxplayer.service && cat /var/lib/lux/luxplayer-state/player-id && "
              "stat -c '%U %n' /var/lib/lux/luxplayer-state && "
              "cp /var/lib/lux/luxplayer-state/player-id /var/lib/lux/player-id.before && sync"),
        check(vm, "panel with the first setup complete", "echo '{\"setupComplete\":true}' >/var/lib/lux/appliance.json && "
              "docker restart luxos-panel && until curl -fsS -o /dev/null http://127.0.0.1/; do sleep 5; done", timeout=1200),
    ]
    page = page_from_lan("LMS", "/services")
    results += [
        outcome("services page in a browser on the LAN, with Roon Server on PCs alone",
                "LMS" in page and ("Roon Server" in page) == (firmware != "rpi")),
        outcome("LMS installed from the services page", "LMS installed" in lms("Install", "LMS installed")),
        check(vm, "LMS answers", LMS_ANSWERS, timeout=1200),
    ]
    return results


def after_reboot(vm):
    return [
        check(vm, "LuxPlayer starts with the same player-id", "until systemctl is-active luxplayer.service; do sleep 2; done; "
              "cat /var/lib/lux/luxplayer-state/player-id; "
              "cmp /var/lib/lux/luxplayer-state/player-id /var/lib/lux/player-id.before", timeout=300),
        check(vm, "panel back after reboot", "until curl -fsS -o /dev/null http://127.0.0.1/; do sleep 5; done; "
              "docker ps --filter name=luxos-panel --format '{{.Status}}'", timeout=1200),
        check(vm, "SSH on after reboot", f"systemctl is-active lux-sshd.service && {SSH} true"),
        check(vm, "SSH off", "luxos-ssh disable && luxos-ssh status | grep -x state=disabled && "
              "! systemctl -q is-active lux-sshd.service && ! iptables -S INPUT | grep -q -- '--dport 22' && "
              "test ! -e /var/lib/lux/ssh/authorized_keys && "
              f"! {SSH} true"),
        check(vm, "LMS back after reboot", f"{LMS_ANSWERS}; docker ps --filter name=lms --format '{{{{.Status}}}}'", timeout=1200),
        outcome("LMS uninstalled from the services page", "LMS uninstalled" in lms("Uninstall", "LMS uninstalled")),
        check(vm, "LMS gone with its image, its data kept", "docker ps --all; docker image ls; "
              "! docker inspect lms >/dev/null 2>&1 && ! docker image ls | grep lyrionmusicserver && ls /var/lib/lux/lms/config"),
    ]


def pc(vm):
    """What the image for PCs alone has: its firmware and boot partition, ZFS, the NVIDIA driver and the kernel for every
    sound card."""
    return [
        check(vm, "firmware", "test -d /sys/firmware/efi && echo uefi || echo bios"),
        check(vm, "boot partition", "findmnt -no TARGET,SOURCE,FSTYPE --mountpoint /boot"),
        check(vm, "kernel command line", "cat /proc/cmdline; uname -r; grep -q preempt=full /proc/cmdline"),
        check(vm, "preemption mode", "cat /sys/kernel/debug/sched/preempt 2>/dev/null || dmesg | grep -i 'dynamic preempt'"),
        check(vm, "kernel modules in the image", "find /usr/lib/modules/$(uname -r) -name '*.ko*' | wc -l; du -sh /usr/lib/modules/$(uname -r)"),
        check(vm, "zpool create", "zpool create -f -m /run/luxtest luxtest /dev/vdb && zpool status luxtest && zfs create luxtest/music && zfs list"),
        check(vm, "zfs version", "zfs version; modinfo -F version zfs"),
        check(vm, "nvidia modules present", "modinfo -F filename nvidia nvidia-modeset nvidia-drm nvidia-uvm; modinfo -F version nvidia"),
        check(vm, "nvidia module load without hardware", "modprobe nvidia", expect_success=False),
        check(vm, "nvidia-smi without hardware", "nvidia-smi", expect_success=False),
        check(vm, "nvidia gsp firmware", "ls /usr/lib/firmware/nvidia/*/"),
        check(vm, "nvidia container toolkit", "nvidia-ctk --version && nvidia-container-cli --version | head -1"),
        check(vm, "nvidia cdi generation without hardware", "nvidia-ctk cdi generate --output=/run/cdi/nvidia.yaml", expect_success=False),
        check(vm, "nvidia vulkan icd", "ls /usr/share/vulkan/icd.d/"),
        check(vm, "snd-usb-audio module", "modprobe snd-usb-audio && lsmod | grep -E '^snd_usb_audio'"),
        check(vm, "every sound driver with its dependencies",
              "cd /usr/lib/modules/$(uname -r) && modules=$(find kernel/sound kernel/drivers/firewire -name '*.ko*' | "
              "sed 's|.*/||; s|\\.ko.*||') && echo \"$(echo $modules | wc -w) modules\" && "
              "for m in snd-oxygen snd-virtuoso snd-ice1724 snd-hdspm snd-emu10k1 snd-ctxfi snd-dice snd-fireface firewire-ohci; do "
              "echo \"$modules\" | grep -qx -- \"$m\" || { echo \"missing $m\"; exit 1; }; done && "
              "modprobe --show-depends --all $modules >/dev/null && modprobe -a snd-oxygen snd-fireface && lsmod | grep -E '^snd_(oxygen|fireface)'"),
        check(vm, "licenses", "ls /usr/share/doc/linux-firmware/WHENCE /usr/share/doc/linux-firmware/LICENCE.nvidia /usr/share/doc/nvidia-kernel-open-dkms/copyright /usr/share/doc/zfs-dkms/copyright /usr/share/doc/nvidia-driver-cuda/copyright /usr/share/doc/firmware-nvidia-gsp/copyright"),
    ]


def main():
    image, firmware, workdir = sys.argv[1:4]
    disk = f"{workdir}/system-{firmware}.qcow2"
    if firmware == "rpi":
        card = f"{workdir}/card.raw"
        with lzma.open(image) as source, open(card, "wb") as target:
            shutil.copyfileobj(source, target)
        subprocess.run(["qemu-img", "create", "-q", "-f", "qcow2", "-F", "raw", "-b", card, disk, "16G"], check=True)
        vm = VM(disk, firmware, workdir, boot=rpi_boot(card, workdir))
    else:
        zfs_disk = f"{workdir}/zfs-{firmware}.qcow2"
        subprocess.run(["qemu-img", "create", "-q", "-f", "qcow2", "-F", "raw", "-b", image, disk], check=True)
        subprocess.run(["qemu-img", "create", "-q", "-f", "qcow2", zfs_disk, "2G"], check=True)
        vm = VM(disk, firmware, workdir, extra_disks=[zfs_disk])
    vm.start()
    vm.wait_for_shell(BOOT_TIMEOUT)

    results = [
        check(vm, "boot completed", "systemctl is-system-running --wait; systemctl --failed --no-legend"),
        check(vm, "root is a read-only squashfs", "findmnt -no SOURCE,FSTYPE,OPTIONS /; findmnt -no FSTYPE / | grep -qx squashfs && findmnt -no OPTIONS / | grep -q '^ro'"),
        check(vm, "write to /usr is refused", "touch /usr/lux-test", expect_success=False),
        check(vm, "storage mounts", "for p in /data /etc /var /tmp /var/lib/docker /var/lib/containerd /var/lib/lux /srv/music; do findmnt -no TARGET,SOURCE,FSTYPE --mountpoint $p || exit 1; done"),
        check(vm, "users and groups", "id luxplayer; getent group audio render docker"),
        check(vm, "docker run hello-world", "docker run --rm hello-world", timeout=1800),
        check(vm, "docker storage on the data partition", "docker info --format '{{.DockerRootDir}} {{.Driver}}'; df -h /var/lib/docker | tail -1"),
        check(vm, "alsa userspace", "aplay --version && aplay -l; ls /usr/share/alsa/ucm2 | head -5"),
        check(vm, "write transient and persistent files",
              "echo transient > /var/tmp/lux-transient && echo transient > /tmp/lux-transient && "
              "echo persistent > /var/lib/lux/lux-persistent && sync"),
    ]
    if firmware == "rpi":
        results.append(check(vm, "data partition grown to the end of the card",
                             "lsblk --bytes -o NAME,START,SIZE,MOUNTPOINTS /dev/vda; test $(df --output=size -BG /data | tail -1 | tr -dc 0-9) -ge 12"))
    else:
        results += pc(vm)

    results += appliance(vm, workdir, firmware)

    vm.reboot(BOOT_TIMEOUT)

    results += after_reboot(vm)
    results += [
        check(vm, "transient files are gone after reboot", "test ! -e /var/tmp/lux-transient && test ! -e /tmp/lux-transient"),
        check(vm, "persistent file survives reboot", "cat /var/lib/lux/lux-persistent"),
        check(vm, "docker image survives reboot", "docker image ls hello-world --format '{{.Repository}}' | grep -qx hello-world"),
    ]
    if firmware != "rpi":
        results.append(check(vm, "zfs pool imported at boot", "zpool status -x luxtest && findmnt /run/luxtest/music"))

    vm.stop()
    print(f"{sum(results)}/{len(results)} checks passed")
    sys.exit(0 if all(results) else 1)


if __name__ == "__main__":
    main()
