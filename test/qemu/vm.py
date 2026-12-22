"""QEMU x86-64 virtual machine driven through its serial console."""

import os
import re
import socket
import subprocess
import time
import uuid

PROMPT = re.compile(rb"root@[^\r\n]*[#$] $")


class VM:
    def __init__(self, disk, firmware, workdir, extra_disks=(), memory="4G", cpus=4):
        self.disk = disk
        self.firmware = firmware
        self.workdir = workdir
        self.extra_disks = list(extra_disks)
        self.memory = memory
        self.cpus = cpus
        self.socket_path = os.path.join(workdir, "serial.sock")
        self.log = open(os.path.join(workdir, f"serial-{firmware}.log"), "ab")
        self.process = None
        self.sock = None
        self.buffer = b""

    def qemu_command(self):
        cmd = [
            "qemu-system-x86_64",
            "-machine", "q35",
            "-accel", "tcg,thread=multi",
            "-cpu", "max",
            "-smp", str(self.cpus),
            "-m", self.memory,
            "-display", "none",
            "-vga", "none",
            "-chardev", f"socket,id=serial0,path={self.socket_path},server=on,wait=on",
            "-serial", "chardev:serial0",
            "-nic", "user,model=virtio-net-pci",
            "-device", "i6300esb",
            "-action", "watchdog=reset",
            "-drive", f"file={self.disk},if=virtio,format=qcow2",
        ]
        for extra in self.extra_disks:
            cmd += ["-drive", f"file={extra},if=virtio,format=qcow2"]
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
        self.sock.sendall(b"stty -echo cols 250; export SYSTEMD_PAGER= SYSTEMD_COLORS=0 TERM=dumb\r")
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
