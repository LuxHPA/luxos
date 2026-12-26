"""Boot test of the Lux OS installation stick under SeaBIOS or OVMF, as a USB disk with an empty disk next to it
and two disks, before and after it, with a FAT volume of its same label, as the card of a Raspberry Pi has.

The FAT partition of the stick gets a network.txt with a static Ethernet address before the boot. The test checks the
medium and the live system, the network of network.txt, the screen with the address, and the installation page from
the LAN, which offers the empty disk and not the stick.

Usage: stick-test.py <stick.iso> <bios|uefi> <workdir>
"""

import subprocess
import sys

from vm import VM, page_from_lan, partition

BOOT_TIMEOUT = 1800
NETWORK = """[ethernet]
address = 10.0.2.15/24
gateway = 10.0.2.2
dns = 10.0.2.3
"""

results = []


def check(vm, title, command, expect_success=True, timeout=600):
    status, output = vm.run(command, timeout)
    passed = (status == 0) == expect_success
    results.append(passed)
    print(f"{'PASS' if passed else 'FAIL'}: {title} (exit {status})")
    for line in output.splitlines():
        print(f"    {line}")
    sys.stdout.flush()


def outcome(title, passed, detail=""):
    results.append(passed)
    print(f"{'PASS' if passed else 'FAIL'}: {title}")
    if detail:
        print(f"    {detail}")
    sys.stdout.flush()


def main():
    iso, firmware, workdir = sys.argv[1:4]
    stick = f"{workdir}/stick-{firmware}.raw"
    disk = f"{workdir}/stick-{firmware}.qcow2"
    target = f"{workdir}/target-{firmware}.qcow2"
    subprocess.run(["cp", iso, stick], check=True)
    subprocess.run(["mcopy", "-o", "-i", partition(stick, 3), "-", "::/network.txt"], input=NETWORK.encode(), check=True)
    subprocess.run(["qemu-img", "create", "-q", "-f", "qcow2", "-F", "raw", "-b", stick, disk], check=True)
    subprocess.run(["qemu-img", "create", "-q", "-f", "qcow2", target, "40G"], check=True)

    cards = [f"{workdir}/card-{place}-{firmware}.qcow2" for place in ("before", "after")]
    for card in cards:
        subprocess.run(["mformat", "-C", "-i", f"{card}.raw", "-T", "131072", "-v", "LUXOS", "::"], check=True)
        subprocess.run(["qemu-img", "convert", "-O", "qcow2", f"{card}.raw", card], check=True)

    vm = VM(disk, firmware, workdir, disks_before=cards[:1], extra_disks=[cards[1], target])
    vm.start()
    vm.wait_for_shell(BOOT_TIMEOUT)

    check(vm, "boot completed", "systemctl is-system-running --wait; systemctl --failed --no-legend")
    check(vm, "firmware", "test -d /sys/firmware/efi && echo uefi || echo bios")
    check(vm, "medium, live system and FAT partition",
          "findmnt -no SOURCE,FSTYPE /run/luxos/medium /run/luxos/stick /; "
          "findmnt -no FSTYPE /run/luxos/medium | grep -x iso9660 && findmnt -no FSTYPE /run/luxos/stick | grep -x vfat && "
          "findmnt -no FSTYPE / | grep -x overlay || { journalctl -b --no-pager -u run-luxos-stick.mount; dmesg | grep -i fat; false; }")
    check(vm, "slot image intact", "cd /run/luxos/medium && sha256sum -c luxos-slot.raw.sha256 && ls -l grub.cfg", timeout=1800)
    check(vm, "network of network.txt", "nmcli -g ipv4.method,ipv4.addresses connection show Ethernet; "
          "nmcli -g ipv4.method connection show Ethernet | grep -x manual && "
          "ip -4 -o address show | grep -w 10.0.2.15/24 && ! test -s /run/luxos/network.error")
    check(vm, "name on the network", "hostname; systemctl is-active avahi-daemon.service && test \"$(hostname)\" = lux")
    check(vm, "screen with the address", "systemctl is-active lux-stick-screen.service && cat /sys/class/tty/tty0/active && "
          "cat /run/luxos/screen.next && grep -q http://10.0.2.15 /run/luxos/screen.next")
    # The live system has no HTTP client: a connection to port 80 tells that the page is up
    check(vm, "installation page", "until (exec 3<>/dev/tcp/127.0.0.1/80) 2>/dev/null; do sleep 2; done; "
          "systemctl is-active luxos-installer.service", timeout=600)
    page = page_from_lan("/dev/vdd")
    outcome("installation page in a browser on the LAN offers the empty disk and not the stick",
            "/dev/vdd" in page and "/dev/vdb" not in page, page.replace("\n", " | ")[:600])

    vm.stop()
    print(f"{sum(results)}/{len(results)} checks passed")
    sys.exit(0 if all(results) else 1)


if __name__ == "__main__":
    main()
