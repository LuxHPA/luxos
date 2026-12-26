"""A/B update test of an installed Lux OS disk under SeaBIOS or OVMF.

The disk is the one the installer writes; bundles.img carries good.raucb and unhealthy.raucb (make-test-bundles.sh).
The test boots slot A, changes the persistent /etc, cuts the power while a bundle is written, installs an update that
never becomes healthy, one that hangs the kernel, one that is healthy, then deletes grubenv; it checks the slot booted,
the environment of GRUB, the status of RAUC and the persistent state at every boot.

Usage: update-test.py <disk.raw> <bios|uefi> <workdir> <bundles.img>
"""

import subprocess
import sys
import time

from vm import VM

BOOT_TIMEOUT = 1800
HEALTH_TIMEOUT = 1800

results = []


def check(vm, title, command, expect_success=True, timeout=600):
    status, output = vm.run(command, timeout)
    passed = (status == 0) == expect_success
    results.append(passed)
    print(f"{'PASS' if passed else 'FAIL'}: {title} (exit {status})")
    for line in output.splitlines():
        print(f"    {line}")
    sys.stdout.flush()
    return output


def booted(vm, slot, title):
    check(vm, f"{title}: slot {slot} booted", f"grep -o 'rauc.slot=[AB]' /proc/cmdline; grep -q 'rauc.slot={slot}' /proc/cmdline")


def confirmed(vm, slot, title):
    check(vm, f"{title}: slot {slot} confirmed",
          f"until journalctl -b -u lux-health -o cat | grep -q 'Slot {slot} confirmed'; do sleep 5; done; "
          "journalctl -b -u lux-health -o cat | tail -3",
          timeout=HEALTH_TIMEOUT)
    check(vm, f"{title}: grubenv after the confirmation",
          f"grub-editenv /boot/grub/grubenv list; grub-editenv /boot/grub/grubenv list | grep -qx {slot}_OK=1 && "
          f"grub-editenv /boot/grub/grubenv list | grep -qx {slot}_TRY=0 && ! grub-editenv /boot/grub/grubenv list | grep -q {slot}_TRIAL")
    check(vm, f"{title}: rauc status", "rauc status")


def persistent(vm, title, machine_id):
    check(vm, f"{title}: machine-id and hostname kept",
          f"cat /etc/machine-id; hostnamectl hostname; test \"$(cat /etc/machine-id)\" = {machine_id} && test \"$(hostnamectl hostname)\" = lux-test")
    check(vm, f"{title}: time zone kept", "timedatectl show -p Timezone --value | grep -x Europe/Rome")
    check(vm, f"{title}: mount unit kept", "systemctl is-active srv-music-disk.mount && findmnt -no FSTYPE /srv/music/disk | grep -x tmpfs")
    check(vm, f"{title}: Samba share and user kept", "grep 'lux test share' /etc/samba/smb.conf && pdbedit -L | grep '^luxshare:'")
    check(vm, f"{title}: ZFS pool imported from the cache", "test -s /etc/zfs/zpool.cache && zpool list -H -o name,health luxtest")
    check(vm, f"{title}: network connections kept", "ls /etc/NetworkManager/system-connections | grep .")
    check(vm, f"{title}: /srv/music shared with containers",
          "(findmnt -no PROPAGATION /srv/music | grep -qx shared && "
          "docker run -d --name music -v /srv/music:/music:rslave busybox sleep 600 >/dev/null && "
          "mkdir -p /srv/music/later && mount -t tmpfs later /srv/music/later && touch /srv/music/later/seen && "
          "docker exec music sh -c 'ls /music/later/seen && grep \" /music/disk \" /proc/mounts'; status=$?; "
          "docker rm -f music >/dev/null; umount /srv/music/later; exit $status)", timeout=1200)


def main():
    image, firmware, workdir, bundles = sys.argv[1:5]
    disk = f"{workdir}/update-{firmware}.qcow2"
    zfs_disk = f"{workdir}/update-zfs-{firmware}.qcow2"
    subprocess.run(["qemu-img", "create", "-q", "-f", "qcow2", "-F", "raw", "-b", image, disk], check=True)
    subprocess.run(["qemu-img", "create", "-q", "-f", "qcow2", zfs_disk, "1G"], check=True)
    bundles_disk = f"{workdir}/bundles-{firmware}.qcow2"
    subprocess.run(["qemu-img", "create", "-q", "-f", "qcow2", "-F", "raw", "-b", bundles, bundles_disk], check=True)

    vm = VM(disk, firmware, workdir, extra_disks=[bundles_disk, zfs_disk])
    vm.start()
    vm.wait_for_shell(BOOT_TIMEOUT)

    title = "first boot"
    booted(vm, "A", title)
    confirmed(vm, "A", title)
    check(vm, f"{title}: root, /etc and boot mounts",
          "for target in / /etc /data /boot /var/lib/samba /srv/music; do findmnt -no TARGET,SOURCE,FSTYPE $target || exit 1; done")
    check(vm, f"{title}: watchdog armed", "cat /sys/class/watchdog/watchdog0/identity /sys/class/watchdog/watchdog0/state; "
          "grep -qx active /sys/class/watchdog/watchdog0/state")
    check(vm, f"{title}: rauc configuration by PARTUUID", "cat /run/rauc/system.conf; lsblk -o NAME,PARTLABEL,PARTUUID /dev/vda")
    machine_id = check(vm, f"{title}: machine-id", "cat /etc/machine-id").strip()
    check(vm, f"{title}: set hostname and time zone", "hostnamectl set-hostname lux-test && timedatectl set-timezone Europe/Rome")
    check(vm, f"{title}: add a mount unit",
          "mkdir -p /srv/music/disk && printf '[Mount]\\nWhat=tmpfs\\nWhere=/srv/music/disk\\nType=tmpfs\\n\\n[Install]\\nWantedBy=multi-user.target\\n' "
          ">/etc/systemd/system/srv-music-disk.mount && systemctl daemon-reload && systemctl enable --now srv-music-disk.mount")
    check(vm, f"{title}: add a Samba share and user",
          "printf '[music]\\ncomment = lux test share\\npath = /srv/music\\n' >>/etc/samba/smb.conf && "
          "useradd -M -s /usr/sbin/nologin luxshare && printf 'secret1\\nsecret1\\n' | smbpasswd -a -s luxshare")
    check(vm, f"{title}: create a ZFS pool", "zpool create -f -m none luxtest /dev/vdc && sync")
    check(vm, f"{title}: image /etc/issue", "cat /etc/issue")
    vm.reboot(BOOT_TIMEOUT)
    title = "reboot"
    booted(vm, "A", title)
    confirmed(vm, "A", title)
    persistent(vm, title, machine_id)

    # Power cut while RAUC writes slot B
    check(vm, "power cut: start writing slot B", "mkdir -p /run/bundles && mount -o ro /dev/vdb /run/bundles && "
          "(rauc install /run/bundles/good.raucb >/run/install.log 2>&1 &) && "
          "until [ \"$(busctl get-property de.pengutronix.rauc / de.pengutronix.rauc.Installer Progress 2>/dev/null | awk '{print $2}')\" -ge 40 ]; do sleep 1; done; "
          "busctl get-property de.pengutronix.rauc / de.pengutronix.rauc.Installer Progress; grub-editenv /boot/grub/grubenv list", timeout=1800)
    vm.power_cut()
    vm.start()
    vm.wait_for_shell(BOOT_TIMEOUT)
    title = "after the power cut"
    booted(vm, "A", title)
    confirmed(vm, "A", title)
    check(vm, f"{title}: slot B not bootable", "grub-editenv /boot/grub/grubenv list | grep -qx B_OK=0")
    persistent(vm, title, machine_id)

    # An update that never becomes healthy
    check(vm, "unhealthy update: install", "mkdir -p /run/bundles && mount -o ro /dev/vdb /run/bundles && "
          "rauc install /run/bundles/unhealthy.raucb && grub-editenv /boot/grub/grubenv list", timeout=3600)
    vm.reboot(BOOT_TIMEOUT)
    for attempt in (1, 2, 3):
        title = f"unhealthy update, try {attempt}"
        booted(vm, "B", title)
        check(vm, f"{title}: grubenv", f"grub-editenv /boot/grub/grubenv list; grub-editenv /boot/grub/grubenv list | grep -qx B_TRY={attempt}")
        vm.wait_for_boot(BOOT_TIMEOUT)
    title = "back from the unhealthy update"
    booted(vm, "A", title)
    confirmed(vm, "A", title)
    check(vm, f"{title}: slot B marked bad", "grub-editenv /boot/grub/grubenv list | grep -qx B_OK=0")
    check(vm, f"{title}: the panel of the unhealthy slot replaced by a new one",
          "created=$(date -d \"$(docker inspect --format '{{.Created}}' luxos-panel)\" +%s); booted=$(awk '/^btime/ {print $2}' /proc/stat); "
          "echo \"created $created, booted $booted\"; test $created -ge $booted")
    persistent(vm, title, machine_id)

    # An update whose kernel hangs: the watchdog restarts the machine
    check(vm, "hanging update: install", "mkdir -p /run/bundles && mount -o ro /dev/vdb /run/bundles && "
          "rauc install /run/bundles/unhealthy.raucb && grub-editenv /boot/grub/grubenv list", timeout=3600)
    vm.reboot(BOOT_TIMEOUT)
    for attempt in (1, 2, 3):
        title = f"hanging update, try {attempt}"
        booted(vm, "B", title)
        check(vm, f"{title}: watchdog armed", "grep -qx active /sys/class/watchdog/watchdog0/state")
        vm.sock.sendall(b"echo c > /proc/sysrq-trigger\r")
        started = time.monotonic()
        vm.wait_for_boot(BOOT_TIMEOUT)
        print(f"    restarted {time.monotonic() - started:.0f}s after the hang")
    title = "back from the hanging update"
    booted(vm, "A", title)
    confirmed(vm, "A", title)
    check(vm, f"{title}: slot B marked bad", "grub-editenv /boot/grub/grubenv list | grep -qx B_OK=0")

    # A healthy update
    check(vm, "good update: install", "mkdir -p /run/bundles && mount -o ro /dev/vdb /run/bundles && "
          "rauc install /run/bundles/good.raucb && grub-editenv /boot/grub/grubenv list", timeout=3600)
    vm.reboot(BOOT_TIMEOUT)
    title = "good update"
    booted(vm, "B", title)
    confirmed(vm, "B", title)
    persistent(vm, title, machine_id)
    check(vm, f"{title}: /etc/issue of the new slot", "cat /etc/issue; grep -qx 'Lux OS, updated slot' /etc/issue")
    check(vm, f"{title}: system user of the new slot", "getent passwd luxslot luxshare")

    # grubenv deleted
    check(vm, "grubenv deleted", "rm /boot/grub/grubenv && sync")
    vm.reboot(BOOT_TIMEOUT)
    title = "without grubenv"
    booted(vm, "B", title)
    confirmed(vm, "B", title)
    check(vm, f"{title}: slot B first in the new grubenv", "grub-editenv /boot/grub/grubenv list | grep '^ORDER=B'")
    persistent(vm, title, machine_id)
    vm.reboot(BOOT_TIMEOUT)
    title = "after grubenv was written again"
    booted(vm, "B", title)
    confirmed(vm, "B", title)

    vm.stop()
    print(f"{sum(results)}/{len(results)} checks passed")
    sys.exit(0 if all(results) else 1)


if __name__ == "__main__":
    main()
