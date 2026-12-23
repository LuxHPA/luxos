/* What the console shows of the system: the name, the LAN addresses and the installed services. */
#ifndef LUX_SYSTEM_H
#define LUX_SYSTEM_H

#define SERVICES_FILE "/var/lib/lux/console/services.json"
#define SSH_ENABLED_FILE "/var/lib/lux/ssh/enabled"
#define MAX_ADDRESSES 8

typedef struct {
    char interface[32];
    int wireless;
    int ipv6;
    char address[64];
    int prefix;
} address_t;

typedef struct {
    char hostname[64];
    int addresses;
    address_t address[MAX_ADDRESSES];
    int luxdsp, lms, roon;
} status_t;

/* Reads the host name, the IPv4 addresses of the connected LAN interfaces and the services file. */
void status_read(status_t *status);
int status_equal(const status_t *a, const status_t *b);
/* All the addresses of the connected LAN interfaces, IPv4 first, without IPv6 link-local ones. */
int addresses_all(address_t *out, int max);
/* Reads the services file: {"services": ["luxdsp", "lms", "roon"]}. A missing file means no service. */
void services_read(const char *path, status_t *status);
int ssh_enabled(void);

#endif
