"""QEMU virtual machine driven through its serial console: a PC, or an arm64 machine for the system of the Raspberry Pi."""

import base64
import json
import os
import re
import socket
import subprocess
import sys
import time
import urllib.request
import uuid

import websocket

PROMPT = re.compile(rb"root@[^\r\n]*[#$] $")
# The port of the container that reaches port 80 of the machine through the network of QEMU, as from the LAN
HTTP_PORT = 8080

PC = ["qemu-system-x86_64", "-machine", "q35", "-cpu", "max", "-vga", "std"]
# The processor of the oldest model, with the display and the keyboard that a PC has on its own
RPI = ["qemu-system-aarch64", "-machine", "virt", "-cpu", "cortex-a53", "-device", "virtio-gpu-pci",
       "-device", "qemu-xhci", "-device", "usb-kbd"]

# Whether each check of the test passed
results = []


def partition(image, number):
    """A FAT partition of a disk image, as the mtools name it."""
    table = json.loads(subprocess.run(["sfdisk", "--json", image], check=True, capture_output=True, text=True).stdout)
    return f"{image}@@{table['partitiontable']['partitions'][number - 1]['start'] * 512}"


def rpi_boot(card, workdir):
    """The options that start slot A of the card of a Raspberry Pi in place of its firmware: the initrd and the command
    line of the boot partition with the kernel of Debian, its modules, and the shell that a PC built for the tests has on
    its serial console."""
    boot = partition(card, 2)
    initrd = f"{workdir}/initrd.img"
    subprocess.run(["cp", "/arm64/modules.cpio", initrd], check=True)
    with open(initrd, "ab") as file:
        subprocess.run(["mtype", "-i", boot, "::/initrd.img"], check=True, stdout=file)
    cmdline = subprocess.run(["mtype", "-i", boot, "::/cmdline.txt"], check=True, capture_output=True, text=True).stdout
    with open("/image-overlay/usr/lib/systemd/system/serial-getty@ttyS0.service.d/autologin.conf", "rb") as dropin:
        shell = base64.b64encode(dropin.read()).decode()
    return ["-kernel", "/arm64/vmlinuz", "-initrd", initrd,
            "-append", f"{cmdline.strip()} console=ttyAMA0 loglevel=6 "
                       "rd.systemd.mount-extra=/dev/disk/by-id/virtio-modules:/sysroot/usr/lib/modules:squashfs:ro "
                       f"systemd.set_credential_binary=systemd.unit-dropin.serial-getty@ttyAMA0.service:{shell}",
            "-drive", "file=/arm64/modules.img,if=none,id=modules,format=raw,readonly=on",
            "-device", "virtio-blk-pci,drive=modules,serial=modules"]


def page_from_lan(text, path="/", timeout=120, press=()):
    """The text of a page on port 80 of the machine as a browser on the LAN draws it, once it shows the text or the
    time is out: the panel and the installer draw their pages in the browser only, after the page loaded. The buttons
    to press before, one after the other, are pairs of the selector of what holds the button and of its label."""
    browser = subprocess.Popen(["chromium", "--headless", "--no-sandbox", "--disable-gpu", "--lang=en-US",
                                "--remote-debugging-port=9222", "about:blank"],
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        deadline = time.monotonic() + timeout
        while True:
            try:
                with urllib.request.urlopen("http://127.0.0.1:9222/json/list", timeout=5) as response:
                    target = next(t for t in json.load(response) if t["type"] == "page")
                break
            except (OSError, StopIteration):
                if time.monotonic() > deadline:
                    raise
                time.sleep(0.5)
        devtools = websocket.create_connection(target["webSocketDebuggerUrl"], timeout=30)
        calls = iter(range(1, 1_000_000))

        def call(method, **params):
            number = next(calls)
            devtools.send(json.dumps({"id": number, "method": method, "params": params}))
            while True:
                answer = json.loads(devtools.recv())
                if answer.get("id") == number:
                    return answer.get("result", {})

        def evaluate(expression):
            return call("Runtime.evaluate", expression=expression, returnByValue=True).get("result", {}).get("value")

        call("Page.navigate", url=f"http://127.0.0.1:{HTTP_PORT}{path}")
        for holder, label in press:
            button = (f"[...document.querySelectorAll({json.dumps(holder + ' button:enabled')})]"
                      f".find(button => button.textContent.trim() === {json.dumps(label)})")
            while not evaluate(f"(button => {{ button?.click(); return !!button; }})({button})") and time.monotonic() < deadline:
                time.sleep(1)
        page = ""
        while text not in page and time.monotonic() < deadline:
            time.sleep(1)
            page = evaluate("document.body ? document.body.innerText : ''") or ""
        devtools.close()
        return page
    finally:
        browser.kill()
        browser.wait()


class VM:
    def __init__(self, disk, firmware, workdir, extra_disks=(), disks_before=(), boot=(), memory="4G", cpus=4):
        """The machine starts from the disk, with other disks after and before it, or as the options of boot tell."""
        self.disk = disk
        self.firmware = firmware
        self.workdir = workdir
        self.disks = [*disks_before, disk, *extra_disks]
        self.boot = boot
        self.memory = memory
        self.cpus = cpus
        self.socket_path = os.path.join(workdir, "serial.sock")
        self.monitor_path = os.path.join(workdir, "monitor.sock")
        self.log = open(os.path.join(workdir, f"serial-{firmware}.log"), "ab")
        self.process = None
        self.sock = None
        self.buffer = b""

    def qemu_command(self):
        cmd = [
            *(RPI if self.firmware == "rpi" else PC),
            "-accel", "tcg,thread=multi",
            "-smp", str(self.cpus),
            "-m", self.memory,
            "-display", "none",
            "-chardev", f"socket,id=serial0,path={self.socket_path},server=on,wait=on",
            "-serial", "chardev:serial0",
            "-monitor", f"unix:{self.monitor_path},server=on,wait=off",
            "-nic", f"user,model=virtio-net-pci,hostfwd=tcp:127.0.0.1:{HTTP_PORT}-:80",
            "-device", "i6300esb",
            "-action", "watchdog=reset",
        ]
        for index, disk in enumerate(self.disks):
            cmd += ["-drive", f"file={disk},if=none,id=disk{index},format=qcow2",
                    "-device", f"virtio-blk-pci,drive=disk{index}{',bootindex=0' if disk == self.disk else ''}"]
        cmd += self.boot
        if self.firmware == "uefi":
            vars_path = os.path.join(self.workdir, "OVMF_VARS.fd")
            if not os.path.exists(vars_path):
                subprocess.run(["cp", "/usr/share/OVMF/OVMF_VARS_4M.fd", vars_path], check=True)
            cmd += [
                "-drive", "if=pflash,format=raw,unit=0,readonly=on,file=/usr/share/OVMF/OVMF_CODE_4M.fd",
                "-drive", f"if=pflash,format=raw,unit=1,file={vars_path}",
            ]
        return cmd

    def start(self):
        if os.path.exists(self.socket_path):
            os.unlink(self.socket_path)
        self.process = subprocess.Popen(self.qemu_command())
        while not os.path.exists(self.socket_path):
            time.sleep(0.2)
        self.sock = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
        self.sock.connect(self.socket_path)
        self.sock.settimeout(1)
        self.buffer = b""

    def read_until(self, pattern, timeout):
        regex = re.compile(pattern) if isinstance(pattern, bytes) else pattern
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            match = regex.search(self.buffer)
            if match:
                consumed = self.buffer[: match.end()]
                self.buffer = self.buffer[match.end():]
                return consumed, match
            try:
                chunk = self.sock.recv(65536)
            except socket.timeout:
                continue
            if not chunk:
                break
            self.log.write(chunk)
            self.log.flush()
            self.buffer += chunk
        raise TimeoutError(f"pattern {regex.pattern!r} not seen within {timeout}s")

    def wait_for_boot(self, timeout):
        """Waits for the next kernel to start, after any kind of restart, then for its shell."""
        self.read_until(rb"Linux version", timeout)
        self.wait_for_shell(timeout)

    def wait_for_shell(self, timeout):
        self.read_until(PROMPT, timeout)
        # The kernel messages of the test command line stay out of the output of the commands
        self.sock.sendall(b"stty -echo cols 250; dmesg -n 1; export SYSTEMD_PAGER= SYSTEMD_COLORS=0 TERM=dumb\r")
        self.read_until(PROMPT, 60)

    def run(self, command, timeout=300):
        marker = uuid.uuid4().hex
        self.sock.sendall(f"{command}; echo {marker} $?\r".encode())
        output, match = self.read_until(re.compile(rf"{marker} (\d+)".encode()), timeout)
        self.read_until(PROMPT, 60)
        text = output[: match.start()].decode(errors="replace").replace("\r", "").strip()
        return int(match.group(1)), text

    def reboot(self, timeout):
        self.sock.sendall(b"systemctl reboot\r")
        self.read_until(rb"reboot: Restarting system", timeout)
        self.wait_for_shell(timeout)

    def monitor(self, command):
        """Runs a command of the QEMU monitor and returns its output."""
        with socket.socket(socket.AF_UNIX, socket.SOCK_STREAM) as monitor:
            monitor.connect(self.monitor_path)
            monitor.settimeout(30)
            output = b""
            while not output.endswith(b"(qemu) "):
                output += monitor.recv(65536)
            monitor.sendall(command.encode() + b"\n")
            output = b""
            while not output.endswith(b"(qemu) "):
                output += monitor.recv(65536)
        return output.decode(errors="replace")

    def screen(self, path):
        """Saves the screen of the display as a PPM image and returns its size and pixels."""
        self.monitor(f"screendump {path}")
        with open(path, "rb") as image:
            data = image.read()
        header = re.match(rb"P6\s+(\d+)\s+(\d+)\s+\d+\s", data)
        return int(header.group(1)), int(header.group(2)), data[header.end():]

    def press(self, keys):
        """Presses a combination of keys on the keyboard, as "alt-f2"."""
        self.monitor(f"sendkey {keys}")

    def power_cut(self):
        """Stops the machine at once, as a power cut does."""
        self.process.kill()
        self.process.wait()
        self.sock.close()

    def stop(self):
        self.sock.sendall(b"systemctl poweroff\r")
        self.read_until(rb"reboot: Power down", 300)
        try:
            self.process.wait(timeout=60)
        except subprocess.TimeoutExpired:
            self.process.kill()
        self.sock.close()


def outcome(title, passed, detail=""):
    """Records a check and prints it with its detail."""
    results.append(passed)
    print(f"{'PASS' if passed else 'FAIL'}: {title}")
    for line in detail.splitlines():
        print(f"    {line}")
    sys.stdout.flush()


def check(vm, title, command, expect_success=True, timeout=600):
    """Records whether a command on the machine ends as expected, and returns its output."""
    status, output = vm.run(command, timeout)
    outcome(f"{title} (exit {status})", (status == 0) == expect_success, output)
    return output


def finish():
    """Prints how many checks passed and ends the test, with an error when one failed."""
    print(f"{sum(results)}/{len(results)} checks passed")
    sys.exit(0 if all(results) else 1)
