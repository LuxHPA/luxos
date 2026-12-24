# Lux OS console

What the appliance shows on its own screen, and the access that does not need the browser.

| Path | Content |
|---|---|
| `src/` | `lux-console`, in C: the screen with the addresses (tty1) and the recovery menu (tty2) |
| `bin/luxos-ssh` | Turns SSH on and off, for the menu and for Admin |
| `bin/luxos-lan-firewall` | Keeps Admin, LMS, LuxDSP and SSH reachable from the home network only |
| `bin/nm-dispatcher-lux-lan` | Updates the firewall when the network changes |
| `bin/ethernet-dhcp` | Sets Ethernet back to DHCP |
| `units/`, `config/` | The systemd units and the configuration |
| `plymouth/`, `fonts/` | The boot splash and the Geist fonts |
| `install.sh`, `mkosi/` | The installation into the system image |

## Build

```sh
make                                  # needs a C compiler, FreeType and zlib
./install.sh <root> ./lux-console     # installs into a root file system
```
