"""Boot test of the Lux OS system image under SeaBIOS or OVMF.

Usage: system-image-test.py <image.raw> <bios|uefi> <workdir>
"""

import subprocess
import sys

from vm import VM

BOOT_TIMEOUT = 1800


def check(vm, title, command, expect_success=True, timeout=600):
    status, output = vm.run(command, timeout)
    passed = (status == 0) == expect_success
    print(f"{'PASS' if passed else 'FAIL'}: {title} (exit {status})")
    for line in output.splitlines():
        print(f"    {line}")
    sys.stdout.flush()
    return passed


def main():
    image, firmware, workdir = sys.argv[1:4]
    disk = f"{workdir}/system-{firmware}.qcow2"
    zfs_disk = f"{workdir}/zfs-{firmware}.qcow2"
    subprocess.run(["qemu-img", "create", "-q", "-f", "qcow2", "-F", "raw", "-b", image, disk], check=True)
    subprocess.run(["qemu-img", "create", "-q", "-f", "qcow2", zfs_disk, "2G"], check=True)

    vm = VM(disk, firmware, workdir, extra_disks=[zfs_disk])
    vm.start()
    vm.wait_for_shell(BOOT_TIMEOUT)

    results = [
        check(vm, "boot completed", "systemctl is-system-running --wait; systemctl --failed --no-legend"),
        check(vm, "firmware", "test -d /sys/firmware/efi && echo uefi || echo bios"),
        check(vm, "kernel command line", "cat /proc/cmdline; uname -r; grep -q preempt=full /proc/cmdline"),
        check(vm, "preemption mode", "cat /sys/kernel/debug/sched/preempt 2>/dev/null || dmesg | grep -i 'dynamic preempt'"),
        check(vm, "root is a read-only squashfs", "findmnt -no SOURCE,FSTYPE,OPTIONS /; findmnt -no FSTYPE / | grep -qx squashfs && findmnt -no OPTIONS / | grep -q '^ro'"),
        check(vm, "write to /usr is refused", "touch /usr/lux-test", expect_success=False),
        check(vm, "write to /etc is refused", "touch /etc/lux-test", expect_success=False),
        check(vm, "storage mounts", "for p in /data /var /tmp /var/lib/docker /var/lib/containerd /var/lib/lux /etc/NetworkManager/system-connections; do findmnt -no TARGET,SOURCE,FSTYPE --mountpoint $p || exit 1; done"),
        check(vm, "users and groups", "id luxplayer; getent group audio render docker"),
        check(vm, "kernel modules in the image", "find /usr/lib/modules/$(uname -r) -name '*.ko*' | wc -l; du -sh /usr/lib/modules/$(uname -r)"),
        check(vm, "docker run hello-world", "docker run --rm hello-world", timeout=1800),
        check(vm, "docker storage on the data partition", "docker info --format '{{.DockerRootDir}} {{.Driver}}'; df -h /var/lib/docker | tail -1"),
        check(vm, "zpool create", "zpool create -f -m /run/luxtest luxtest /dev/vdb && zpool status luxtest && zfs create luxtest/music && zfs list"),
        check(vm, "zfs version", "zfs version; modinfo -F version zfs"),
        check(vm, "nvidia modules present", "modinfo -F filename nvidia nvidia-modeset nvidia-drm nvidia-uvm; modinfo -F version nvidia"),
        check(vm, "nvidia module load without hardware", "modprobe nvidia", expect_success=False),
        check(vm, "nvidia-smi without hardware", "nvidia-smi", expect_success=False),
        check(vm, "nvidia gsp firmware", "ls /usr/lib/firmware/nvidia/*/"),
        check(vm, "nvidia container toolkit", "nvidia-ctk --version && nvidia-container-cli --version | head -1"),
        check(vm, "nvidia cdi generation without hardware", "nvidia-ctk cdi generate --output=/run/cdi/nvidia.yaml", expect_success=False),
        check(vm, "nvidia vulkan icd", "ls /usr/share/vulkan/icd.d/"),
        check(vm, "alsa userspace", "aplay --version && aplay -l; ls /usr/share/alsa/ucm2 | head -5"),
        check(vm, "snd-usb-audio module", "modprobe snd-usb-audio && lsmod | grep -E '^snd_usb_audio'"),
        check(vm, "licenses", "ls /usr/share/doc/linux-firmware/WHENCE /usr/share/doc/linux-firmware/LICENCE.nvidia /usr/share/doc/nvidia-kernel-open-dkms/copyright /usr/share/doc/zfs-dkms/copyright /usr/share/doc/nvidia-driver-cuda/copyright /usr/share/doc/firmware-nvidia-gsp/copyright"),
        check(vm, "write transient and persistent files",
              "echo transient > /var/tmp/lux-transient && echo transient > /tmp/lux-transient && "
              "echo persistent > /var/lib/lux/lux-persistent && sync"),
    ]

    vm.reboot(BOOT_TIMEOUT)

    results += [
        check(vm, "transient files are gone after reboot", "test ! -e /var/tmp/lux-transient && test ! -e /tmp/lux-transient"),
        check(vm, "persistent file survives reboot", "cat /var/lib/lux/lux-persistent"),
        check(vm, "zfs pool imported at boot", "zpool status -x luxtest && findmnt /run/luxtest/music"),
        check(vm, "docker image survives reboot", "docker image ls hello-world --format '{{.Repository}}' | grep -qx hello-world"),
    ]

    vm.stop()
    print(f"{sum(results)}/{len(results)} checks passed")
    sys.exit(0 if all(results) else 1)


if __name__ == "__main__":
    main()
