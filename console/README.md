# Lux OS console

What the PC and the Raspberry Pi show on their own screen, and the access that does not need the browser.

| Path | Content |
|---|---|
| `src/` | `lux-console`, in C: the screen with the state and the addresses of the services (tty1) and the recovery menu (tty2) |
| `bin/luxos-ssh` | Turns SSH on and off, for the menu and for LuxAdmin |
| `bin/luxos-lan-firewall` | Keeps LuxAdmin, the media servers, LuxDSP, LuxController and SSH reachable from private addresses only: every network and VPN of the home, not the internet |
| `bin/ethernet-dhcp` | Sets Ethernet back to DHCP |
| `units/`, `config/` | The systemd units and the configuration |
| `plymouth/`, `fonts/` | The boot splash and the Geist fonts |
| `install.sh`, `mkosi/` | The build and the installation, shared by the two system images |

## State of the services

The screen checks each installed service on the machine itself. The row says `Starting` until the web page answers, or
until Roon Server listens for the Roon app, then it shows the address. When the port is closed and Docker reports that the
container has stopped, the row says `Stopped`.

## Display

The console draws on `/dev/fb0`, and writes text where there is none. It follows the framebuffer when a graphics driver
brings it later or replaces the one of the firmware. On the Raspberry Pi the firmware sets the framebuffer up at power on;
with HDMI as the sound output it comes from the video driver of the kernel.

## Build

```sh
make                                  # needs a C compiler, FreeType and zlib
./install.sh <root> ./lux-console     # installs into a root file system
```
